using GameEngine.Web;
using Microsoft.AspNetCore.Mvc;
using Model.Interface;
using Model.Web;

namespace Stationfall_Lambda.Controllers;

/// <summary>
///     Lists and deletes a session's saved games. Neither touches the game world, so this controller takes no
///     engine and its requests skip <see cref="GameWorldLock" /> (see <see cref="DoesNotUseTheGameWorldAttribute" />).
///     Saving and restoring do use the world, and stay on <see cref="StationfallController" />.
/// </summary>
[ApiController]
[Route("Stationfall/saveGame")]
[DoesNotUseTheGameWorld]
public class StationfallSavedGamesController(ISavedGameRepository savedGameRepository) : ControllerBase
{
    public const string TableName = "stationfall_savegame";

    [HttpGet]
    public async Task<List<SavedGame>> GetAllSavedGames([FromQuery] string sessionId)
    {
        var results = await savedGameRepository.GetSavedGames(sessionId, TableName);
        return results
            .OrderByDescending(s => s.SavedOn)
            .Select(s => new SavedGame(s.Id, s.Name, s.SavedOn))
            .ToList();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteSavedGame(string id, [FromQuery] string sessionId)
    {
        await savedGameRepository.DeleteSavedGameAsync(id, sessionId, TableName);
        return Ok();
    }
}
