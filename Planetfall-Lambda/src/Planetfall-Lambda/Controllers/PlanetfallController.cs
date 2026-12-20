using System.Text;
using GameEngine.Hints.Oracle;
using GameEngine.Web;
using Microsoft.AspNetCore.Mvc;
using Model.AIGeneration.Requests;
using Model.Hints;
using Model.Interface;
using Model.Web;
using Planetfall.Hints;

namespace Lambda.Controllers;

[ApiController]
[Route("[controller]")]
public class PlanetfallController(
    ILogger<PlanetfallController> logger,
    IGameEngine engine,
    ISessionRepository sessionRepository,
    ISavedGameRepository savedGameRepository,
    IHintOracle hintOracle,
    // Optional so a game host without a narrator voice still constructs; every GameResponse is
    // signed through it so the narrate endpoint only ever speaks text this server produced.
    ITextToSpeechClient? narrator = null,
    // Optional for the same reason: Blather's and the Ambassador's quoted lines in their own voices.
    CharacterVoices? characterVoices = null
)
    : ControllerBase
{
    private const string SaveGameTableName = "planetfall_savegame";
    private const string SessionTableName = "planetfall_session";

    /// <summary>
    ///     Speaks a game response in the narrator's voice, for the client's optional narrator-voice
    ///     preference. See <see cref="Narration" />. Only a response this server signed is spoken (403
    ///     otherwise); 204 when there is nothing to say or narration is unavailable.
    /// </summary>
    [HttpPost]
    [Route("narrate")]
    public async Task<IActionResult> Narrate([FromBody] NarrationRequest request,
        [FromServices] ITextToSpeechClient textToSpeech, CancellationToken cancellationToken)
    {
        var result = await Narration.Speak(textToSpeech, request, cancellationToken, characterVoices);
        if (!result.Authorized)
            return StatusCode(StatusCodes.Status403Forbidden);

        return result.Audio is null ? NoContent() : Ok(result.Audio);
    }

    /// <summary>
    ///     Read-only hint endpoint. Loads the session's game state, runs the hint engine, and returns a
    ///     hint — WITHOUT consuming a turn or writing the session back (asking for help is free).
    /// </summary>
    [HttpPost]
    [Route("hint")]
    public async Task<HintApiResponse> Hint([FromBody] HintApiRequest request)
    {
        await engine.InitializeEngine();

        // The intro GET saves the opening (issue #608), but a hint can still arrive with no saved session,
        // so "no saved session" is ambiguous: it's either a brand-new player at turn zero (the game intro
        // is on their screen right now) or a genuinely stale/lost session mid-game. The client-supplied
        // hint history disambiguates:
        //  - no session + no hint conversation  -> new player; persist the initialized opening state
        //    before hinting it, so their next hint is not mistaken for a stale session.
        //  - no session + an existing conversation -> stale (they were clearly mid-game); refuse honestly
        //    rather than silently giving opening-scene hints for a late-game situation.
        var savedSession = await GetSavedSession(request.SessionId);
        if (string.IsNullOrEmpty(savedSession) && request.History is { Count: > 0 })
            return new HintApiResponse(
                "I can't find a game in progress for this session, so there's nothing to hint about yet. " +
                "Start or restore a game first.", IsHint: false);

        if (string.IsNullOrEmpty(savedSession))
            // This initializes session storage but does not advance the game or consume a turn.
            await WriteSession(request.SessionId);
        else
            RestoreSession(savedSession);

        var service = new HintOracleService(new PlanetfallOracleProvider(), hintOracle);
        var (text, isHint) = await service.GetHint(new OracleHintRequest(
            engine.Context!, request.Question, request.History ?? [], request.Transcript));

        // Deliberately no WriteSession() here: hints are read-only and consume no turn.
        return new HintApiResponse(text, isHint);
    }

    [HttpPost]
    public async Task<GameResponse> Index([FromBody] GameRequest request)
    {
        await engine.InitializeEngine();

        // Set the NoGeneratedResponses flag from the request
        engine.NoGeneratedResponses = request.NoGeneratedResponses;

        var savedSession = await GetSavedSession(request.SessionId);
        if (!string.IsNullOrEmpty(savedSession)) RestoreSession(savedSession);

        logger.LogInformation($"Request: {request.Input} (NoGeneratedResponses: {request.NoGeneratedResponses})");
        var response = await engine.GetResponse(request.Input);
        logger.LogInformation($"Response: {response}");

        await WriteSession(request.SessionId);
        return await Narration.Sign(narrator, new GameResponse(response!, engine));
    }

    [HttpPost]
    [Route("restoreGame")]
    public async Task<GameResponse> RestoreGame([FromBody] RestoreGameRequest request)
    {
        await engine.InitializeEngine();
        var gameData = await savedGameRepository.GetSavedGame(request.Id, request.ClientId, SaveGameTableName);

        if (string.IsNullOrEmpty(gameData))
            throw new ArgumentException($"Saved gamed {request.Id} had empty game data");

        RestoreSession(gameData);

        var sb = new StringBuilder();
        sb.AppendLine(
            await engine.GenerationClient.GenerateNarration(new AfterRestoreGameRequest(engine.LocationDescription), string.Empty));
        sb.AppendLine();
        sb.AppendLine(await engine.GetResponse("look"));

        await WriteSession(request.SessionId);
        return await Narration.Sign(narrator, new GameResponse(sb.ToString(), engine));
    }

    [HttpPost]
    [Route("saveGame")]
    public async Task<string> SaveGame([FromBody] SaveGameRequest request)
    {
        await engine.InitializeEngine();
        var savedSession = await GetSavedSession(request.SessionId);

        if (string.IsNullOrEmpty(savedSession))
            throw new ArgumentException("Session had empty game data before attempting save game.");

        RestoreSession(savedSession);
        var encodedText = GetGameData();
        await savedGameRepository.SaveGame(request.Id, request.ClientId, request.Name, encodedText, SaveGameTableName);
        return await engine.GenerateSaveGameNarration();
    }

    [HttpGet]
    [Route("saveGame")]
    public async Task<List<SavedGame>> GetAllSavedGames([FromQuery] string sessionId)
    {
        var results = await savedGameRepository.GetSavedGames(sessionId, SaveGameTableName);
        return results
            .OrderByDescending(s => s.SavedOn)
            .Select(s => new SavedGame(s.Id, s.Name, s.SavedOn))
            .ToList();
    }

    [HttpDelete]
    [Route("saveGame/{id}")]
    public async Task<IActionResult> DeleteSavedGame(string id, [FromQuery] string sessionId)
    {
        await engine.InitializeEngine();
        await savedGameRepository.DeleteSavedGameAsync(id, sessionId, SaveGameTableName);
        return Ok();
    }

    [HttpGet]
    public async Task<GameResponse> Index([FromQuery] string sessionId)
    {
        await engine.InitializeEngine();
        var savedSession = await GetSavedSession(sessionId);
        if (string.IsNullOrEmpty(savedSession))
        {
            // Issue #608: every request builds a new engine, and every build rolls the chronometer's
            // start time. Save this one, so the time the intro shows is the time the first move
            // continues from. Unsaved, the first move rolled again and the clock could run backwards.
            // Saving advances nothing: /hint saves a turn-zero player's opening the same way.
            await WriteSession(sessionId);
            return await Narration.Sign(narrator, new GameResponse(engine.IntroText, engine));
        }

        RestoreSession(savedSession);

        // A reload before the first move restores the opening saved above. Show the intro again, as
        // the first load did, not a "look".
        // TurnSequence, not Moves: Moves skips free commands (look, inventory, score, time; issue
        // #354), and the other characters still act on those turns. A player who has typed only free
        // commands is at Moves == 0 but is past the opening, so the reload must show a "look".
        if (engine.TurnSequence == 0)
            return await Narration.Sign(narrator, new GameResponse(engine.IntroText, engine));

        var response = await engine.GetResponse("look");
        return await Narration.Sign(narrator, new GameResponse(response!, engine));
    }

    private async Task WriteSession(string sessionId)
    {
        var encodedText = GetGameData();
        await sessionRepository.WriteSessionState(sessionId, encodedText, SessionTableName);
    }

    private string GetGameData()
    {
        var bytesToEncode = Encoding.UTF8.GetBytes(engine.SaveGame());
        var encodedText = Convert.ToBase64String(bytesToEncode);
        return encodedText;
    }

    private void RestoreSession(string savedGame)
    {
        var decodedBytes = Convert.FromBase64String(savedGame);
        var decodedText = Encoding.UTF8.GetString(decodedBytes);
        engine.RestoreGame(decodedText);
    }

    private async Task<string?> GetSavedSession(string sessionId)
    {
        var savedGame = await sessionRepository.GetSessionState(sessionId, SessionTableName);
        return savedGame;
    }
}