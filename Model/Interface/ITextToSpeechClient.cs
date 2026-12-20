namespace Model.Interface;

/// <summary>
///     Turns a piece of game text into spoken audio in the narrator's voice. Used by the web clients'
///     optional "narrator voice" preference; the engine itself never calls it.
///     <para>
///     It also issues and checks <em>narration tokens</em>. The narrate endpoint is public, so it only
///     speaks text this server produced: every game response is signed with a token, and a narrate
///     request must bring back the response and the token it came with. Without that, anyone could make
///     the narrator say anything and bill it to the account.
///     </para>
/// </summary>
public interface ITextToSpeechClient
{
    /// <summary>
    ///     Speaks <paramref name="text" /> and returns the encoded audio, or <c>null</c> when narration is
    ///     unavailable (no API key configured, or the provider refused or failed the request). Never throws
    ///     for those cases: a missing voice must degrade to a silent game, not a broken one.
    /// </summary>
    Task<NarrationAudio?> Synthesize(string text, CancellationToken cancellationToken = default);

    /// <summary>
    ///     As <see cref="Synthesize" />, but in a character's voice rather than the narrator's. The voice id
    ///     comes from the server's own configuration, never from a caller.
    /// </summary>
    Task<NarrationAudio?> SynthesizeInVoice(string text, string voiceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    ///     A token proving this server produced <paramref name="response" /> in <paramref name="locationName" />,
    ///     or <c>null</c> when narration is unavailable (in which case the client never asks to narrate).
    /// </summary>
    Task<string?> CreateNarrationToken(string response, string? locationName);

    /// <summary>Whether <paramref name="token" /> was issued by this server for exactly this text and room.</summary>
    Task<bool> IsNarrationTokenValid(string response, string? locationName, string? token);
}

/// <summary>Encoded audio and the MIME type needed to play it.</summary>
public record NarrationAudio(byte[] Audio, string ContentType);
