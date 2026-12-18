using Model.Interface;
using Model.Web;

namespace GameEngine.Web;

/// <summary>
///     The shared narration logic behind every game's controller: signing responses as they go out, and
///     the body of the <c>narrate</c> action, so each controller only maps the result to HTTP. Stateless:
///     it never touches the engine or the session.
/// </summary>
public static class Narration
{
    /// <summary>The outcome of a narrate request.</summary>
    /// <param name="Authorized">False when the request did not carry a token this server issued for its text.</param>
    /// <param name="Audio">The spoken audio, or <c>null</c> when there is nothing to say or narration is unavailable.</param>
    public record Result(bool Authorized, NarrationResponse? Audio);

    /// <summary>
    ///     Speaks a response this server produced. The token must match the response and room exactly, so
    ///     the endpoint cannot be used to make the narrator say arbitrary text (or to spend the account's
    ///     credits on it). The server, not the caller, picks the words to speak (see <see cref="NarrationScript" />).
    /// </summary>
    public static async Task<Result> Speak(ITextToSpeechClient textToSpeech, NarrationRequest request,
        CancellationToken cancellationToken = default)
    {
        var response = request.Response ?? string.Empty;
        if (!await textToSpeech.IsNarrationTokenValid(response, request.LocationName, request.Token))
            return new Result(false, null);

        var spoken = request.Opening
            ? NarrationScript.OpeningDescription(response, request.LocationName)
            : NarrationScript.WithoutRoomName(response, request.LocationName);

        var audio = await textToSpeech.Synthesize(spoken, cancellationToken);
        return new Result(true,
            audio is null ? null : new NarrationResponse(Convert.ToBase64String(audio.Audio), audio.ContentType));
    }

    /// <summary>
    ///     Attaches the narration token to an outgoing response. Never fails the turn: with no narrator, or
    ///     if signing goes wrong, the response simply goes out unsigned and the client stays silent.
    /// </summary>
    public static async Task<GameResponse> Sign(ITextToSpeechClient? textToSpeech, GameResponse response)
    {
        if (textToSpeech is null)
            return response;

        try
        {
            var token = await textToSpeech.CreateNarrationToken(response.Response, response.LocationName);
            return token is null ? response : response with { NarrationToken = token };
        }
        catch (Exception)
        {
            return response;
        }
    }
}
