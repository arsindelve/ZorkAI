using System.Text;
using Microsoft.AspNetCore.Mvc;
using Model.AIGeneration.Requests;
using Model.Interface;
using Model.Web;

namespace Lambda.Controllers;

[ApiController]
[Route("[controller]")]
public class ZorkOneController(
    ILogger<ZorkOneController> logger,
    IGameEngine engine,
    ISessionRepository sessionRepository,
    ISavedGameRepository savedGameRepository
)
    : ControllerBase
{
    private const string SaveGameTableName = "zork1_savegame";
    private const string SessionTableName = "zork1_session";
    private const string SessionStepsTableName = "zork1_session_steps";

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

        await WriteSession(request.SessionId, request.Input, response!);
        return new GameResponse(response!, engine);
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
            await engine.GenerationClient.GenerateNarration(new AfterRestoreGameRequest(engine.LocationDescription), String.Empty));
        sb.AppendLine();
        sb.AppendLine(await engine.GetResponse("look"));

        await WriteSession(request.SessionId, "restore", sb.ToString());
        return new GameResponse(sb.ToString(), engine);
    }

    [HttpPost]
    [Route("saveGame")]
    public async Task<string> SaveGame([FromBody] SaveGameRequest request)
    {
        await engine.InitializeEngine();
        var (savedSession, _) = await GetSavedSessionWithHistory(request.SessionId);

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
        await engine.InitializeEngine();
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

    /// <summary>
    ///     Speaks a piece of game text in the narrator's voice, for the client's optional narrator-voice
    ///     preference. Stateless: it never touches the engine or the session. The voice client comes in
    ///     through <c>[FromServices]</c> rather than the constructor so only this action depends on it.
    ///     Returns 204 when there is nothing to say or narration is unavailable, so the client just stays
    ///     silent.
    /// </summary>
    [HttpPost]
    [Route("narrate")]
    public async Task<IActionResult> Narrate([FromBody] NarrationRequest request,
        [FromServices] ITextToSpeechClient textToSpeech, CancellationToken cancellationToken)
    {
        var audio = await textToSpeech.Synthesize(request.Text, cancellationToken);
        if (audio is null)
            return NoContent();

        return Ok(new NarrationResponse(Convert.ToBase64String(audio.Audio), audio.ContentType));
    }

    [HttpGet]
    public async Task<GameResponse> Index([FromQuery] string sessionId)
    {
        await engine.InitializeEngine();
        var (savedSession, history) = await GetSavedSessionWithHistory(sessionId);
        
        if (!string.IsNullOrEmpty(savedSession))
        {
            RestoreSession(savedSession);
            var response = string.IsNullOrEmpty(history) ? await engine.GetResponse("look") : history;
            return new GameResponse(response!, engine);
        }

        return new GameResponse(engine.IntroText, engine);
    }

    private async Task WriteSession(string sessionId, string input, string response)
    {
        await sessionRepository.WriteSessionState(sessionId, GetGameData(), SessionTableName);
        // TurnSequence, not Moves: Moves no longer advances on "free" commands like look/score/
        // inventory (issue #354), so it's no longer guaranteed unique per request. Using it as the
        // DynamoDB sort key here would silently overwrite the previous turn's history row whenever a
        // free command follows a real one at the same Moves count.
        await sessionRepository.WriteSessionStep(sessionId, engine.TurnSequence, input, response, SessionStepsTableName);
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

    private async Task<(string?, string?)> GetSavedSessionWithHistory(string sessionId)
    {
        var savedGame = await sessionRepository.GetSessionState(sessionId, SessionTableName);
        string history = await sessionRepository.GetSessionStepsAsText(sessionId, SessionStepsTableName);
        return (savedGame, history);
    }
    
    private async Task<string?> GetSavedSession(string sessionId)
    {
        var savedGame = await sessionRepository.GetSessionState(sessionId, SessionTableName);
        return savedGame;
    }
}