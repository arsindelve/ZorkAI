using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Model.Interface;

namespace GameEngine.Web;

/// <summary>
///     A character who speaks in their own voice rather than the narrator's.
/// </summary>
/// <param name="Key">The answer the speaker classifier gives for this character, e.g. "blather".</param>
/// <param name="VoiceId">The ElevenLabs voice. Fixed server-side, like the narrator's.</param>
/// <param name="Description">How the classifier should recognise the character.</param>
/// <param name="NamePattern">
///     Matches how the game text names the character. A turn that never names them is never sent to
///     the classifier for them: the game always attributes their lines by name somewhere in the turn,
///     so a turn without the name is one where they are not speaking.
/// </param>
public record CharacterVoice(string Key, string VoiceId, string Description, Regex NamePattern);

/// <summary>One stretch of a turn to speak, in a character's voice or (when <see cref="VoiceId" /> is null) the narrator's.</summary>
public record VoicedSegment(string Text, string? VoiceId);

/// <summary>
///     Splits a turn's spoken text so the characters' quoted lines can go to their own voices.
///     <para>
///     The rule, from the game's owner: a quote is only voiced by a character when it is <em>clearly</em>
///     theirs. Everything else - signs, labels, recordings, Veldina, a character the game has no voice for,
///     a quote the classifier is unsure about, a classifier that is down or slow - is read by the narrator,
///     exactly as before. A wrong voice is much worse than a missed one, so every doubt falls to the narrator.
///     </para>
/// </summary>
public partial class CharacterVoices(
    IReadOnlyList<CharacterVoice> characters,
    ISpeakerClassifier classifier,
    ILogger<CharacterVoices>? logger = null,
    TimeSpan? classifierTimeout = null)
{
    /// <summary>
    ///     How sure the classifier must be before a character gets the line. Chosen on 203 quoted phrases
    ///     from Planetfall labelled by hand: at 0.9 none of them went to the wrong voice.
    /// </summary>
    public const double MinimumConfidence = 0.9;

    /// <summary>
    ///     The player is waiting on the voice. The classifier typically answers in about 150 ms; if it has
    ///     not answered by this, the narrator reads the whole turn.
    /// </summary>
    public static readonly TimeSpan ClassifierTimeout = TimeSpan.FromSeconds(1);

    public IReadOnlyList<CharacterVoice> Characters => characters;

    /// <summary>
    ///     The segments to speak, in order. A single narrator segment holding all of <paramref name="text" />
    ///     whenever no quote is clearly a character's.
    /// </summary>
    public async Task<IReadOnlyList<VoicedSegment>> Split(string text, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<VoicedSegment> narratorOnly = [new VoicedSegment(text, null)];

        var quotes = Quote().Matches(text);
        if (quotes.Count == 0)
            return narratorOnly;

        var present = characters.Where(c => c.NamePattern.IsMatch(text)).ToList();
        if (present.Count == 0)
            return narratorOnly;

        IReadOnlyList<SpeakerVerdict>? verdicts;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(classifierTimeout ?? ClassifierTimeout);
            verdicts = await classifier.Classify(text,
                quotes.Select(Spoken).ToList(),
                present.ToDictionary(c => c.Key, c => c.Description),
                timeout.Token);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Speaker classification failed; the narrator reads the whole turn.");
            return narratorOnly;
        }

        if (verdicts is null || verdicts.Count != quotes.Count)
            return narratorOnly;

        var segments = new List<VoicedSegment>();
        var position = 0;
        for (var i = 0; i < quotes.Count; i++)
        {
            var voice = VoiceFor(verdicts[i], present);
            if (voice is null)
                continue;

            var quote = quotes[i];
            Add(segments, text[position..quote.Index], null);
            Add(segments, Spoken(quote), voice);
            position = quote.Index + quote.Length;
        }

        if (segments.Count == 0)
            return narratorOnly;

        Add(segments, text[position..], null);
        return segments;
    }

    private static string? VoiceFor(SpeakerVerdict verdict, IEnumerable<CharacterVoice> present) =>
        verdict.Confidence >= MinimumConfidence
            ? present.FirstOrDefault(c => c.Key == verdict.Speaker)?.VoiceId
            : null;

    /// <summary>
    ///     Adds a stretch of text, skipping any with nothing to say (the comma between two quotes) and
    ///     joining it to the previous stretch when the voice is the same.
    /// </summary>
    private static void Add(List<VoicedSegment> segments, string text, string? voiceId)
    {
        text = text.Trim();
        if (!Speakable().IsMatch(text))
            return;

        if (segments.Count > 0 && segments[^1].VoiceId == voiceId)
            segments[^1] = segments[^1] with { Text = $"{segments[^1].Text} {text}" };
        else
            segments.Add(new VoicedSegment(text, voiceId));
    }

    /// <summary>The words inside a quote, without the quotation marks.</summary>
    private static string Spoken(Match quote) =>
        quote.Groups["straight"].Success ? quote.Groups["straight"].Value : quote.Groups["curly"].Value;

    // Straight quotes are what the authored text uses; the language models sometimes answer with curly ones.
    [GeneratedRegex("\"(?<straight>[^\"]+)\"|“(?<curly>[^”]+)”")]
    private static partial Regex Quote();

    [GeneratedRegex(@"\w")]
    private static partial Regex Speakable();
}
