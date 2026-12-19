using Model.Interface;
using ZorkAI.Jev;

namespace GameEngine.Web;

/// <summary>
///     <see cref="ISpeakerClassifier" /> backed by Jev, TypeSafe AI's decision model. Jev writes no prose:
///     it answers typed questions about a passage by choosing from a fixed set of answers, with a
///     confidence for its choice - exactly the "who says this?" question, at a fraction of a chat
///     model's cost and latency. One request per turn: the turn is the state, each quote one question.
///     <para>
///     Only the question lives here. The request, the key, the model and failure reporting are the shared
///     <see cref="IJevClient" />'s job.
///     </para>
/// </summary>
public class JevSpeakerClassifier(IJevClient jev) : ISpeakerClassifier
{
    /// <summary>Names this caller in the Jev client's failure reports.</summary>
    public const string Feature = "speaker-classifier";

    /// <summary>
    ///     Pinned here rather than taken from <see cref="JevClient.DefaultModel" />, so moving the shared
    ///     default for another feature cannot quietly change who speaks what. Measured with
    ///     <c>CharacterVoiceTests</c>: 1.13.0 gave no wrong voices in repeated runs, while 1.16.0 once voiced a
    ///     sign ("Patrol Issue.") as Blather. Move it only after rerunning that test.
    /// </summary>
    public const string Model = "jev-1.13.0";

    private const string NoneDescription =
        "None of the above speaks it: a sign, label, screen, recording, announcement, title, someone " +
        "else, or it is not clear who speaks it.";

    public async Task<IReadOnlyList<SpeakerVerdict>?> Classify(string passage, IReadOnlyList<string> quotes,
        IReadOnlyDictionary<string, string> candidates, CancellationToken cancellationToken = default)
    {
        if (quotes.Count == 0)
            return [];

        // Jev always picks something, so "none" must be on offer for a quote no candidate speaks.
        var options = candidates.ToDictionary(c => c.Key, c => c.Value);
        options[SpeakerVerdict.None] = NoneDescription;

        var questions = quotes
            .Select((quote, i) => (Key: QuestionKey(i), Question: JevQuestion.Choice(
                $"Who speaks this quoted phrase aloud in the passage: \"{quote}\"? Choose a character only " +
                "when the passage makes it clear that they are the one saying it.",
                options)))
            .ToDictionary(q => q.Key, q => q.Question);

        var answers = await jev.AskAsync(Feature, passage, questions, Model, cancellationToken);
        if (answers is null)
            return null;

        var verdicts = new List<SpeakerVerdict>(quotes.Count);
        for (var i = 0; i < quotes.Count; i++)
        {
            // An answer without a choice or confidence is no decision: the narrator reads the turn.
            if (!answers.TryGetValue(QuestionKey(i), out var answer) || answer.Choice is null ||
                answer.Confidence is not { } confidence)
                return null;

            verdicts.Add(new SpeakerVerdict(answer.Choice, confidence));
        }

        return verdicts;
    }

    private static string QuestionKey(int index) => $"q{index}";
}
