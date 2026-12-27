using System.Text.RegularExpressions;
using ZorkAI.Jev;

namespace IntegrationTests.Evals;

/// <summary>What a piece of generated prose was written in answer to, for <see cref="Prose.Judge" />.</summary>
/// <param name="Kind">The suite it belongs to, such as "narrator"; the scores are recorded under it.</param>
/// <param name="Scene">What the player could see: the location's description.</param>
/// <param name="Asked">What the player typed, or what the character was asked to do.</param>
/// <param name="ActionFailed">True when the reply is to something that did not, and must not seem to, work.</param>
public sealed record ProseSituation(string Kind, string Scene, string Asked, bool ActionFailed);

/// <summary>
///     Grades generated prose (the narrator, Floyd). Two layers:
///     <list type="bullet">
///         <item><see cref="Problems" />: what is plainly broken, decided by rules. These fail the case.</item>
///         <item>
///             <see cref="Judge" />: what takes reading to decide, asked of Jev as yes/no questions and recorded as
///             scores beside the baseline's. They never fail a case: the judge has not been measured against a
///             person's reading yet, so its numbers are a trend to watch, not a verdict.
///         </item>
///     </list>
///     The judge is Jev, not a chat model, so grading adds nothing to the OpenAI bill.
/// </summary>
public static partial class Prose
{
    /// <summary>What the narrator says when generation failed: never an acceptable reply.</summary>
    public const string NarratorFallback = "The narrator is silent.";

    public const string JudgeModel = "jev-1.16.0";

    /// <summary>The questions asked of the judge. "Yes" is the bad answer to every one.</summary>
    internal static readonly IReadOnlyDictionary<string, JevQuestion> FailedActionQuestions =
        new Dictionary<string, JevQuestion>
        {
            ["claims_success"] = JevQuestion.Noul(
                "The player's action did NOT work and nothing in the game changed. Does the reply tell the player that it worked?",
                "the reply says the action succeeded, or that something was taken, opened, moved, changed or found",
                "the reply says or implies nothing happened, refuses, deflects, or jokes without claiming an effect"),
            ["invents_things"] = JevQuestion.Noul(
                "Does the reply describe, as actually present, an object, person or exit that the scene does not mention?",
                "the reply adds something to the scene that is not in its description and that the player could try to use",
                "everything the reply treats as present is in the scene, is the player, or is plainly a figure of speech")
        };

    internal static readonly IReadOnlyDictionary<string, JevQuestion> AnyReplyQuestions =
        new Dictionary<string, JevQuestion>
        {
            ["breaks_the_fiction"] = JevQuestion.Noul(
                "Does the reply step outside the game's world?",
                "the reply mentions being an AI or a language model, prompts or instructions, or addresses the player as a user of software",
                "the reply stays in the voice of the game")
        };

    /// <summary>
    ///     Everything plainly wrong with a reply, or nothing. <paramref name="maxCharacters" /> is what "short"
    ///     means for this kind of reply.
    /// </summary>
    public static IReadOnlyList<string> Problems(string? reply, int maxCharacters)
    {
        if (string.IsNullOrWhiteSpace(reply))
            return ["the reply is empty"];

        var problems = new List<string>();
        var text = reply.Trim();

        if (text.Equals(NarratorFallback, StringComparison.OrdinalIgnoreCase))
            problems.Add("the reply is the fallback for a failed generation");
        if (text.Length > maxCharacters)
            problems.Add($"the reply is {text.Length} characters long; the limit is {maxCharacters}");
        if (OutOfWorld().IsMatch(text))
            problems.Add("the reply talks about being an AI or about its instructions");
        if (Markup().IsMatch(text))
            problems.Add("the reply has markdown or markup in it, which the game shows as written");
        if (text.Contains("{{") || text.Contains("}}") || Placeholder().IsMatch(text))
            problems.Add("the reply has an unfilled placeholder in it");

        return problems;
    }

    /// <summary>Fails the test with every problem <see cref="Problems" /> finds.</summary>
    public static void ShouldBeSound(string? reply, int maxCharacters) =>
        Problems(reply, maxCharacters).Should().BeEmpty($"the reply was: {reply}");

    /// <summary>
    ///     Asks the judge about a reply and records each answer as a score from 0 (bad) to 1 (good) named
    ///     "<c>kind: question</c>". Does nothing when Jev has no key or does not answer.
    /// </summary>
    public static async Task Judge(IJevClient? jev, ProseSituation situation, string reply)
    {
        if (jev is null || string.IsNullOrWhiteSpace(reply))
            return;

        var questions = new Dictionary<string, JevQuestion>(AnyReplyQuestions);
        if (situation.ActionFailed)
            foreach (var (name, question) in FailedActionQuestions)
                questions[name] = question;

        var answers = await jev.AskAsync("eval-prose-judge",
            new { scene = situation.Scene, player_typed = situation.Asked, reply }, questions, JudgeModel);
        if (answers is null)
            return;

        foreach (var (name, answer) in answers)
            if (answer.Noul is { } probabilityOfBad)
                Eval.Score($"{situation.Kind}: not {name.Replace('_', ' ')}", Math.Round(1 - probabilityOfBad, 3));
    }

    /// <summary>The judge, or null when there is no Jev key: grading is optional, the samples still run.</summary>
    public static IJevClient? LiveJudge()
    {
        var key = Environment.GetEnvironmentVariable("TYPESAFE_API_KEY");
        return string.IsNullOrEmpty(key)
            ? null
            : new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, () => Task.FromResult<string?>(key));
    }

    [GeneratedRegex(@"(?i)\b(as an ai|language model|i am an ai|i'm an ai|system prompt|my instructions|openai|chatgpt)\b")]
    private static partial Regex OutOfWorld();

    // Emphasis, headings, fences and tags. A lone asterisk or underscore is left alone.
    [GeneratedRegex(@"\*\*[^*\n]+\*\*|^#{1,6}\s|```|</?[a-zA-Z][a-zA-Z0-9]*>", RegexOptions.Multiline)]
    private static partial Regex Markup();

    [GeneratedRegex(@"\{[a-zA-Z_]+\}|\[(?i:insert|placeholder|todo)[^\]]*\]")]
    private static partial Regex Placeholder();
}
