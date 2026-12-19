namespace Model.Interface;

/// <summary>
///     Decides who speaks each quoted phrase in a piece of game text, so the narrator voice can hand a
///     character's lines to that character's voice. Used only by narration; the engine never calls it.
/// </summary>
public interface ISpeakerClassifier
{
    /// <summary>
    ///     For each phrase in <paramref name="quotes" />, in order, who speaks it aloud in
    ///     <paramref name="passage" />: one of the keys of <paramref name="candidates" /> (whose values
    ///     describe each character), or <see cref="SpeakerVerdict.None" />.
    /// </summary>
    /// <returns>
    ///     One verdict per quote, or <c>null</c> when the decision is unavailable (no key, the service
    ///     failed or was too slow). Never throws for those cases: the caller falls back to the narrator.
    /// </returns>
    Task<IReadOnlyList<SpeakerVerdict>?> Classify(string passage, IReadOnlyList<string> quotes,
        IReadOnlyDictionary<string, string> candidates, CancellationToken cancellationToken = default);
}

/// <summary>Who speaks a quoted phrase, and how sure the classifier is (0 to 1).</summary>
public record SpeakerVerdict(string Speaker, double Confidence)
{
    /// <summary>None of the candidates speaks the phrase.</summary>
    public const string None = "none";
}
