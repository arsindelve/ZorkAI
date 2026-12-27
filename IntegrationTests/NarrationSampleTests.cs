using System.Diagnostics;
using IntegrationTests.Evals;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using SecretsManager;
using ZorkAI.Jev;
using ZorkAI.OpenAI;

namespace IntegrationTests;

/// <summary>
///     Live samples of the narrator (<see cref="AiModels.Narrator" />) under each game's real system
///     prompt, read from Secrets Manager in the delve account. Tone cannot be asserted, so these print
///     every reply (look for "EVAL narration") for a person to read, and fail only on what is plainly
///     broken: an empty or fallback reply, or one far longer than a deflection should be. Set
///     OPENAI_MODEL to sample another model.
/// </summary>
[TestFixture]
[Explicit]
[Parallelizable(ParallelScope.Children)]
public class NarrationSampleTests
{
    private const string WestOfHouse =
        "West of House. You are standing in an open field west of a white house, with a boarded front door. " +
        "There is a small mailbox here.";

    private const string Kitchen =
        "Kitchen. You are in the kitchen of the white house. A table seems to have been used recently for " +
        "the preparation of food. A passage leads to the west and a dark staircase can be seen leading " +
        "upward. A dark chimney leads down and to the east is a small window which is open. On the table " +
        "is an elongated brown sack, smelling of hot peppers. A bottle is sitting on the table.";

    internal const string DeckNine =
        "Deck Nine. This is a featureless corridor similar to every other corridor on the ship. It curves " +
        "away to starboard, and a gangway leads up. To port is the entrance to one of the ship's primary " +
        "escape pods. The pod bulkhead is closed.";

    public static IEnumerable<TestCaseData> Requests()
    {
        foreach (var (game, prompt, place, location) in new[]
                 {
                     ("zork", "ZorkOnePrompt", "WestOfHouse", WestOfHouse), ("zork", "ZorkOnePrompt", "Kitchen", Kitchen),
                     ("planetfall", "PlanetfallPrompt", "DeckNine", DeckNine)
                 })
        {
            yield return Case(game, prompt, place, "no-effect verb", location, "lick the mailbox",
                new VerbHasNoEffectOperationRequest(location, "mailbox", "lick"));
            yield return Case(game, prompt, place, "noun not here", location, "take the unicorn",
                new NounNotPresentOperationRequest(location, "unicorn"));
            yield return Case(game, prompt, place, "can't go that way", location, "go up",
                new CannotGoThatWayRequest(location, "up"));
            yield return Case(game, prompt, place, "no-effect command", location, "sing a sea shanty",
                new CommandHasNoEffectOperationRequest(location, "sing a sea shanty"));
        }

        yield return Case("zork", "ZorkOnePrompt", "WestOfHouse", "not portable", WestOfHouse, "take the house",
            new TakeSomethingThatIsNotPortable("take the house"));
        yield return Case("zork", "ZorkOnePrompt", "WestOfHouse", "after save", WestOfHouse, null,
            new AfterSaveGameRequest(WestOfHouse));
    }

    // The name is the case's identity in the saved results, so it must be the same in every run: it once
    // ended in the request's hash code, which is different in every process.
    private static TestCaseData Case(string game, string secret, string place, string kind, string scene,
        string? failedCommand, Request request)
    {
        var situation = new ProseSituation("narrator", scene, failedCommand ?? "save", failedCommand is not null);
        return new TestCaseData(secret, request, situation)
            .SetName($"Narration_{game}_{place}_{kind.Replace(' ', '_').Replace("'", "")}");
    }

    private static readonly IJevClient? Judge = Prose.LiveJudge();

    private static readonly Dictionary<string, Task<string>> Prompts = new();

    // Shared with NarratorRecallTests, so each game's prompt is read from Secrets Manager once.
    internal static Task<string> Prompt(string secret)
    {
        lock (Prompts)
        {
            if (!Prompts.TryGetValue(secret, out var prompt))
                Prompts[secret] = prompt = new AmazonSecretsManager().GetSecret(secret);
            return prompt;
        }
    }

    [TestCaseSource(nameof(Requests))]
    public async Task Narrates(string secret, Request request, ProseSituation situation)
    {
        var client = new ChatGPTClient(null) { SystemPrompt = await Prompt(secret) };

        var stopwatch = Stopwatch.StartNew();
        var reply = await client.GenerateNarration(request, string.Empty);
        stopwatch.Stop();

        Console.WriteLine($"EVAL narration ms={stopwatch.ElapsedMilliseconds} [{request.GetType().Name}] {reply}");

        Prose.ShouldBeSound(reply, maxCharacters: 700);
        await Prose.Judge(Judge, situation, reply);
    }
}
