using System.Text;
using Microsoft.AspNetCore.Mvc;
using Model.AIGeneration.Requests;
using Model.Interface;
using Model.Web;

namespace Stationfall_Lambda.Controllers;

[ApiController]
[Route("[controller]")]
public class StationfallController(
    ILogger<StationfallController> logger,
    IGameEngine engine,
    ISessionRepository sessionRepository,
    ISavedGameRepository savedGameRepository
)
    : ControllerBase
{
    private const string SaveGameTableName = "stationfall_savegame";

    // Must match StationfallGame.SessionTableName — the engine and this controller both name the table.
    private const string SessionTableName = "stationfall_session";

    // NOTE: Planetfall's controller also exposes a POST /hint endpoint. It is deliberately absent here:
    // the hint oracle needs a game-specific IOracleProvider (a game bible) and Stationfall doesn't have one yet. See the
    // matching note in Startup.ConfigureServices.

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
            await engine.GenerationClient.GenerateNarration(new AfterRestoreGameRequest(engine.LocationDescription), string.Empty));
        sb.AppendLine();
        sb.AppendLine(await engine.GetResponse("look"));

        await WriteSession(request.SessionId);
        return new GameResponse(sb.ToString(), engine);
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
            // Issue #608 (found in Planetfall): every request builds a new engine, and every build
            // rolls the chronometer's start time. Save this one, so the time the intro shows is the
            // time the first move continues from. Unsaved, the first move rolled again and the clock
            // could run backwards. Saving advances nothing.
            await WriteSession(sessionId);
            return new GameResponse(engine.IntroText, engine);
        }

        RestoreSession(savedSession);

        // A reload before the first move restores the opening saved above. Show the intro again, as
        // the first load did, not a "look".
        // TurnSequence, not Moves: Moves skips free commands (look, inventory, score, time; issue
        // #354), and the other characters still act on those turns. A player who has typed only free
        // commands is at Moves == 0 but is past the opening, so the reload must show a "look".
        if (engine.TurnSequence == 0)
            return new GameResponse(engine.IntroText, engine);

        var response = await engine.GetResponse("look");
        return new GameResponse(response!, engine);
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
