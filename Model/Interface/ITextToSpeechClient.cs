namespace Model.Interface;

/// <summary>
///     Turns a piece of game text into spoken audio in the narrator's voice. Used by the web clients'
///     optional "narrator voice" preference; the engine itself never calls it.
/// </summary>
public interface ITextToSpeechClient
{
    /// <summary>
    ///     Speaks <paramref name="text" /> and returns the encoded audio, or <c>null</c> when narration is
    ///     unavailable (no API key configured, or the provider refused or failed the request). Never throws
    ///     for those cases: a missing voice must degrade to a silent game, not a broken one.
    /// </summary>
    Task<NarrationAudio?> Synthesize(string text, CancellationToken cancellationToken = default);
}

/// <summary>Encoded audio and the MIME type needed to play it.</summary>
public record NarrationAudio(byte[] Audio, string ContentType);
