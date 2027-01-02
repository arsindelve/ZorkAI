using ZorkAI.OpenAI;
using Model.AIParsing;
using System.Reflection;
using ChatLambda;
using FluentAssertions.Execution;
using GameEngine;
using Model;
using Planetfall;
using Planetfall.Location.Feinstein;
using ZorkAI.Jev;
using ZorkOne;
using ZorkOne.Location;
using PlanetfallWalkthrough = Planetfall.Tests.Walkthrough;
using ZorkWalkthrough = ZorkOne.Tests.Walkthrough;

namespace IntegrationTests;

/// <summary>
///     Zork I from the mailbox to the barrow, with all the parsing live: the OpenAI command parser, Jev for the
///     pronouns and for what to take or drop, the conversation classifier and the narrator, as the game is deployed:
///     nothing is a stand-in, so it needs credentials for the game's AWS account (Secrets Manager, the Floyd Lambda).
///     The script, its expected replies and
///     its fixed dice are those of the unit-test walkthrough, which runs on a canned parser.
/// </summary>
[TestFixture(LiveWalkthrough.JevTakesAndDrops)]
[TestFixture(LiveWalkthrough.GptTakesAndDrops)]
[Explicit("Calls Jev, OpenAI and the AWS account the game is deployed in")]
[Category(LiveWalkthrough.Category)]
[NonParallelizable] // the Repository is static
public class LiveZorkWalkthroughTests(string takesAndDrops) : ZorkWalkthrough.WalkthroughTestBase
{
    protected override GameEngine<ZorkI, ZorkIContext> StartGame()
    {
        var engine = LiveGame.Start<ZorkI, ZorkIContext>(LiveWalkthrough.ParseConversation, LiveWalkthrough.ListParser,
            LiveWalkthrough.JevFor(takesAndDrops), asInProduction: true);
        engine.Context.Verbosity = Verbosity.Verbose;
        Repository.GetLocation<WestOfHouse>().Init();
        return engine;
    }

    [Test]
    public Task WinsTheGame()
    {
        return LiveWalkthrough.Play(typeof(ZorkWalkthrough.WalkthroughTestOne), async (input, setup, expected) =>
        {
            if (setup is not null)
                InvokeGodMode(setup);

            await Do(input, expected);
            return LastResponse;
        });
    }
}

/// <summary>
///     Planetfall from Deck Nine to the cure, with all the parsing live, as in <see cref="LiveZorkWalkthroughTests" />.
///     Floyd is the real one: what he is told goes to the Floyd Lambda, and he acts on its answer.
/// </summary>
[TestFixture(LiveWalkthrough.JevTakesAndDrops)]
[TestFixture(LiveWalkthrough.GptTakesAndDrops)]
[Explicit("Calls Jev, OpenAI and the AWS account the game is deployed in")]
[Category(LiveWalkthrough.Category)]
[NonParallelizable] // the Repository is static
public class LivePlanetfallWalkthroughTests(string takesAndDrops) : PlanetfallWalkthrough.WalkthroughTestBase
{
    protected override bool FloydIsCanned => false;

    protected override GameEngine<PlanetfallGame, PlanetfallContext> StartGame()
    {
        // The base class arranges its conversation mock after this; the live engine never asks it.
        GetTarget();

        var engine = LiveGame.Start<PlanetfallGame, PlanetfallContext>(LiveWalkthrough.ParseConversation,
            LiveWalkthrough.ListParser, LiveWalkthrough.JevFor(takesAndDrops), asInProduction: true);
        engine.Context.Verbosity = Verbosity.Verbose;
        Repository.GetLocation<DeckNine>().Init();

        // The script neither eats nor sleeps, so the warnings are put off, as they are in the unit tests.
        engine.Context.SleepNotifications.NextWarningAt = engine.Context.CurrentTime + 100000;
        engine.Context.HungerNotifications.NextWarningAt = engine.Context.CurrentTime + 100000;
        return engine;
    }

    [Test]
    public Task WinsTheGame()
    {
        return LiveWalkthrough.Play(typeof(PlanetfallWalkthrough.WalkthroughTestOne), async (input, setup, expected) =>
        {
            await DoWithSetup(input, setup, expected);
            return LastResponse;
        });
    }
}

internal static class LiveWalkthrough
{
    public const string Category = "LiveWalkthrough";

    /// <summary>
    ///     What production falls back to when Jev gives no answer for a take or drop (it answers "overloaded" now and
    ///     then): the GPT list parser. A walkthrough is about winning with live parsing, not about which model read it.
    /// </summary>
    public static IAITakeAndAndDropParser ListParser => new OpenAITakeAndDropListParser(null);

    /// <summary>The game as it is played: Jev picks what a take or drop means.</summary>
    public const string JevTakesAndDrops = "Jev takes and drops";

    /// <summary>
    ///     The game as it is played while Jev has no answer for a take or drop: every one of them goes to the GPT list
    ///     parser. Jev still settles the pronouns.
    /// </summary>
    public const string GptTakesAndDrops = "GPT takes and drops";

    public static Func<IJevClient, IJevClient>? JevFor(string takesAndDrops) =>
        takesAndDrops == GptTakesAndDrops ? jev => new SilentOnTakeAndDrop(jev) : null;

    private sealed class SilentOnTakeAndDrop(IJevClient jev) : IJevClient
    {
        public Task<IReadOnlyDictionary<string, JevAnswer>?> AskAsync(string feature, object state,
            IReadOnlyDictionary<string, JevQuestion> questions, string? model = null,
            CancellationToken cancellationToken = default) =>
            feature == GameEngine.Item.ItemProcessor.TakeDropSelector.Feature
                ? Task.FromResult<IReadOnlyDictionary<string, JevAnswer>?>(null)
                : jev.AskAsync(feature, state, questions, model, cancellationToken);
    }

    /// <summary>What is said to a character, read as in production: the Floyd Lambda behind the Jev gate.</summary>
    public static IParseConversation ParseConversation(IJevClient jev)
    {
        return new JevGatedParseConversation(
            new ParseConversation(null, Microsoft.Extensions.Logging.Abstractions.NullLogger<ParseConversation>.Instance), jev);
    }

    /// <summary>
    ///     Plays every row of a unit-test walkthrough in order and prints the transcript. A wrong reply doesn't stop the
    ///     game: they are all reported at the end, each with its command.
    /// </summary>
    public static async Task Play(Type walkthrough, Func<string, string?, string[], Task<string>> step)
    {
        var rows = walkthrough.GetMethod("Walkthrough")!.GetCustomAttributes<TestCaseAttribute>()
            .Select(row => row.Arguments).ToList();
        rows.Should().HaveCountGreaterThan(300, "the whole game must be played");

        using var all = new AssertionScope();
        for (var i = 0; i < rows.Count; i++)
        {
            var input = (string)rows[i][0]!;
            using var _ = new AssertionScope($"the reply to command {i + 1}, \"{input}\",");
            var reply = await step(input, (string?)rows[i][1], rows[i].Skip(2).Cast<string>().ToArray());
            TestContext.Out.WriteLine($"{i + 1}> {input}\n{reply.Trim()}\n");
        }
    }
}
