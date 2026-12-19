using System.Diagnostics;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using SecretsManager;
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
        foreach (var (game, prompt, location) in new[]
                 {
                     ("zork", "ZorkOnePrompt", WestOfHouse), ("zork", "ZorkOnePrompt", Kitchen),
                     ("planetfall", "PlanetfallPrompt", DeckNine)
                 })
        {
            yield return Case(game, prompt, "no-effect verb", new VerbHasNoEffectOperationRequest(location, "mailbox", "lick"));
            yield return Case(game, prompt, "noun not here", new NounNotPresentOperationRequest(location, "unicorn"));
            yield return Case(game, prompt, "can't go that way", new CannotGoThatWayRequest(location, "up"));
            yield return Case(game, prompt, "no-effect command", new CommandHasNoEffectOperationRequest(location, "sing a sea shanty"));
        }

        yield return Case("zork", "ZorkOnePrompt", "not portable", new TakeSomethingThatIsNotPortable("take the house"));
        yield return Case("zork", "ZorkOnePrompt", "after save", new AfterSaveGameRequest(WestOfHouse));
    }

    private static TestCaseData Case(string game, string secret, string kind, Request request)
    {
        return new TestCaseData(secret, request).SetName($"Narration_{game}_{kind.Replace(' ', '_')}_{request.GetHashCode()}");
    }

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
    public async Task Narrates(string secret, Request request)
    {
        var client = new ChatGPTClient(null) { SystemPrompt = await Prompt(secret) };

        var stopwatch = Stopwatch.StartNew();
        var reply = await client.GenerateNarration(request, string.Empty);
        stopwatch.Stop();

        Console.WriteLine($"EVAL narration ms={stopwatch.ElapsedMilliseconds} [{request.GetType().Name}] {reply}");

        reply.Should().NotBeNullOrWhiteSpace();
        reply.Should().NotBe("The narrator is silent. ");
        reply.Length.Should().BeLessThan(700);
    }
}
