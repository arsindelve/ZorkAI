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
    /// <param name="characterVoices">
    ///     The game's character voices, if it has any: their quoted lines are spoken in their own voices.
    ///     Without it, or whenever a turn has no line clearly theirs, the narrator reads everything.
    /// </param>
    public static async Task<Result> Speak(ITextToSpeechClient textToSpeech, NarrationRequest request,
        CancellationToken cancellationToken = default, CharacterVoices? characterVoices = null)
    {
        var response = request.Response ?? string.Empty;
        if (!await textToSpeech.IsNarrationTokenValid(response, request.LocationName, request.Token))
            return new Result(false, null);

        var spoken = request.Opening
            ? NarrationScript.OpeningDescription(response, request.LocationName)
            : NarrationScript.WithoutRoomName(response, request.LocationName);

        var audio = await SpeakInCharacter(textToSpeech, characterVoices, spoken, cancellationToken)
                    ?? await textToSpeech.Synthesize(spoken, cancellationToken);
        return new Result(true,
            audio is null ? null : new NarrationResponse(Convert.ToBase64String(audio.Audio), audio.ContentType));
    }

    /// <summary>
    ///     The turn with its characters' lines in their own voices, or <c>null</c> to have the narrator read
    ///     it all: when the game has no character voices, no line is clearly a character's, or any clip
    ///     fails (half a turn missing would be worse than the narrator reading it whole).
    /// </summary>
    private static async Task<NarrationAudio?> SpeakInCharacter(ITextToSpeechClient textToSpeech,
        CharacterVoices? characterVoices, string spoken, CancellationToken cancellationToken)
    {
        if (characterVoices is null)
            return null;

        // Prepared (whitespace collapsed, length capped) before splitting, so the cap applies to the whole
        // turn rather than to each voice's share of it.
        var segments = await characterVoices.Split(ElevenLabsTextToSpeechClient.PrepareText(spoken), cancellationToken);
        if (segments.All(s => s.VoiceId is null))
            return null;

        var clips = await Task.WhenAll(segments.Select(s => s.VoiceId is null
            ? textToSpeech.Synthesize(s.Text, cancellationToken)
            : textToSpeech.SynthesizeInVoice(s.Text, s.VoiceId, cancellationToken)));
        if (clips.Any(c => c is null))
            return null;

        // MP3 is a stream of self-contained frames, so clips in the same format play back to back when
        // their bytes are joined. One clip keeps the client's single audio element untouched.
        return new NarrationAudio(clips.SelectMany(c => c!.Audio).ToArray(), clips[0]!.ContentType);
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
