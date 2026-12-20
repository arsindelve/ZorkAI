using GameEngine.Web;
using Microsoft.AspNetCore.Mvc;
using Model.Interface;
using Model.Web;

namespace Lambda.Controllers;

/// <summary>
///     Speaks a game response in the narrator's voice. It never touches the game world, so this controller
///     takes no engine and its requests skip <see cref="GameWorldLock" />: the voice provider can take
///     seconds, and the client asks right after every response, so a narration must not hold up anyone's
///     next turn (see <see cref="DoesNotUseTheGameWorldAttribute" />).
/// </summary>
[ApiController]
[Route("ZorkOne")]
[DoesNotUseTheGameWorld]
public class ZorkOneNarrationController : ControllerBase
{
    /// <summary>
    ///     Speaks a game response in the narrator's voice, for the client's optional narrator-voice
    ///     preference. See <see cref="Narration" />. Only a response this server signed (its
    ///     <see cref="GameResponse.NarrationToken" />) is spoken - anything else is 403, so the public
    ///     endpoint cannot be used to make the narrator say arbitrary text on the account's credits.
    ///     Returns 204 when there is nothing to say or narration is unavailable, so the client stays silent.
    /// </summary>
    [HttpPost("narrate")]
    public async Task<IActionResult> Narrate([FromBody] NarrationRequest request,
        [FromServices] ITextToSpeechClient textToSpeech, CancellationToken cancellationToken)
    {
        var result = await Narration.Speak(textToSpeech, request, cancellationToken);
        if (!result.Authorized)
            return StatusCode(StatusCodes.Status403Forbidden);

        return result.Audio is null ? NoContent() : Ok(result.Audio);
    }
}
