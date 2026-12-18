using Model.Interface;
using Model.Web;

namespace GameEngine.Web;

/// <summary>
///     The body of every game's <c>narrate</c> action, so each controller only maps the result to HTTP
///     (audio → 200, <c>null</c> → 204). Stateless: it never touches the engine or the session.
/// </summary>
public static class Narration
{
    /// <returns>The spoken audio, or <c>null</c> when there is nothing to say or narration is unavailable.</returns>
    public static async Task<NarrationResponse?> Speak(ITextToSpeechClient textToSpeech, NarrationRequest request,
        CancellationToken cancellationToken = default)
    {
        var audio = await textToSpeech.Synthesize(request.Text, cancellationToken);
        return audio is null ? null : new NarrationResponse(Convert.ToBase64String(audio.Audio), audio.ContentType);
    }
}
