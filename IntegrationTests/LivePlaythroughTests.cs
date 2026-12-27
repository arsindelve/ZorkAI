using ChatLambda;
using CloudWatch;
using CloudWatch.Model;
using GameEngine;
using GameEngine.Item;
using IntegrationTests.Evals;
using Microsoft.Extensions.Logging.Abstractions;
using Model;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.AIParsing;
using Model.Intent;
using Model.Interface;
using Model.Item;
using Model.Location;
using Moq;
using Planetfall;
using Planetfall.Item.Kalamontee.Mech;
using Planetfall.Item.Kalamontee.Mech.FloydPart;
using Planetfall.Location.Kalamontee.Mech;
using SecretsManager;
using ZorkAI.Jev;
using ZorkOne;
using ZorkOne.Item;
using ZorkOne.Location;

namespace IntegrationTests;

/// <summary>
///     One line a player types in a <see cref="Playthrough" />, and what must be true of the game afterwards.
/// </summary>
/// <param name="Typed">What the player types: natural wording, so the models have something to do.</param>
/// <param name="Check">Names what must hold afterwards, and says whether it does.</param>
/// <param name="Parse">
///     The parse a correct command parser gives, as its tags; null when the game reads the line itself. Used
///     only to prove, with no model, that the script can be played to the end.
/// </param>
/// <param name="Means">For that same proof: the line with its pronouns filled in, as a correct resolver would.</param>
/// <param name="Names">For that same proof: the things a correct take or drop parser lists.</param>
/// <param name="NarratorAnswers">True when nothing in the game answers the line, so the narrator must.</param>
internal sealed record PlayStep(string Typed, (string What, Func<IContext, bool> Holds) Check, string? Parse = null,
    string? Means = null, string[]? Names = null, bool NarratorAnswers = false);

/// <summary>Builds the engine for one game, so a <see cref="Playthrough" /> need not know which game it is.</summary>
internal interface IPlaythroughGame
{
    /// <summary>The engine with nothing live: the parsers given, a stand-in narrator, nobody to talk to.</summary>
    IGameEngine Scripted(IAITakeAndAndDropParser lists, Func<IGlobalCommandFactory, IIntentParser> parser,
        IGenerationClient narrator);

    /// <summary>The engine as the deployed game builds it, with its narrator's prompt. CloudWatch logging is off.</summary>
    Task<IGameEngine> Live(IJevClient jev);
}

internal sealed class PlaythroughGame<TGame, TContext> : IPlaythroughGame
    where TGame : class, IInfocomGame, new()
    where TContext : Context<TGame>, new()
{
    public IGameEngine Scripted(IAITakeAndAndDropParser lists, Func<IGlobalCommandFactory, IIntentParser> parser,
        IGenerationClient narrator)
    {
        var conversation = new Mock<IParseConversation>();
        conversation.Setup(c => c.ParseAsync(It.IsAny<string>())).ReturnsAsync((false, string.Empty));

        var game = new GameEngine<TGame, TContext>(new ItemProcessorFactory(lists),
            parser(new TGame().GetGlobalCommandFactory()), narrator, Mock.Of<ISecretsManager>(),
            Mock.Of<ICloudWatchLogger<TurnLog>>(), conversation.Object, takeAndDropParser: lists);
        // The first room of an engine built this way has nothing in it until it is told to fill itself.
        game.Context.CurrentLocation.Init();
        return game;
    }

    public async Task<IGameEngine> Live(IJevClient jev)
    {
        var conversation = new JevGatedParseConversation(
            new ParseConversation(null, NullLogger<ParseConversation>.Instance), jev);

        // The constructor the deployed game uses, so every client is the one production builds. Only the
        // CloudWatch logging is off: a test run is not a player's session.
        var game = new GameEngine<TGame, TContext>(NullLogger<GameEngine<TGame, TContext>>.Instance,
            new AmazonSecretsManager(), conversation, jev) { CloudLoggingEnabled = false };

        // InitializeEngine gives the narrator its prompt from Secrets Manager and carries on without it when
        // that fails. A narrator with no prompt is not the one players get, so find out here.
        (await new AmazonSecretsManager().GetSecret(new TGame().SystemPromptSecretKey)).Should().NotBeNullOrWhiteSpace();
        await game.InitializeEngine();
        return game;
    }
}

/// <summary>A short game: where it starts and the lines typed, each with its checkpoint.</summary>
/// <param name="Start">Puts the player where the script begins, and returns the room.</param>
internal sealed record Playthrough(string Name, IPlaythroughGame Game, Func<IContext, ILocation> Start, PlayStep[] Steps)
{
    public override string ToString() => Name;

    private static (string, Func<IContext, bool>) In<T>() where T : class, ILocation, new() =>
        ($"the player is in {typeof(T).Name}", c => c.CurrentLocation is T);

    private static (string, Func<IContext, bool>) Holding<T>() where T : IItem, new() =>
        ($"the player holds the {typeof(T).Name}", c => c.HasItem<T>());

    private static string Act(string verb, params string[] nouns) =>
        $"<intent>act</intent><verb>{verb}</verb>" + string.Concat(nouns.Select(n => $"<noun>{n}</noun>"));

    private static string Move(string direction) => $"<intent>move</intent><direction>{direction}</direction>";

    /// <summary>
    ///     Zork I from the mailbox to the cellar: the opening every player plays, through each kind of line the
    ///     models read (an action, a pronoun, movement by description, taking and dropping several things, and
    ///     one thing the game has no answer for).
    /// </summary>
    public static readonly Playthrough ZorkOpening = new("Zork I: mailbox to cellar",
        new PlaythroughGame<ZorkI, ZorkIContext>(), _ => Repository.GetLocation<WestOfHouse>(),
        [
            new("open the mailbox", ("the mailbox is open", _ => Repository.GetItem<Mailbox>().IsOpen), Act("open", "mailbox")),
            new("grab the leaflet", Holding<Leaflet>(), "<intent>take</intent><verb>take</verb><noun>leaflet</noun>", Names: ["leaflet"]),
            new("read it", Holding<Leaflet>(), Act("read", "leaflet"), Means: "read leaflet"),
            new("walk around to the north side of the house", In<NorthOfHouse>(), Move("north")),
            new("head east", In<BehindHouse>(), Move("east")),
            new("open the window", ("the kitchen window is open", _ => Repository.GetItem<KitchenWindow>().IsOpen), Act("open", "window")),
            new("climb in through the window", In<Kitchen>(), Move("in")),
            new("pick up the sack and the bottle", ("the player holds the sack and the bottle",
                    c => c.HasItem<BrownSack>() && c.HasItem<Bottle>()),
                "<intent>take</intent><verb>take</verb><noun>sack</noun><noun>bottle</noun>", Names: ["sack", "bottle"]),
            new("drop the bottle", ("the player holds the sack and not the bottle",
                    c => c.HasItem<BrownSack>() && !c.HasItem<Bottle>()),
                "<intent>drop</intent><verb>drop</verb><noun>bottle</noun>", Names: ["bottle"]),
            new("go through the doorway to the west", In<LivingRoom>(), Move("west")),
            new("take the lamp and the sword", ("the player holds the lamp and the sword",
                    c => c.HasItem<Lantern>() && c.HasItem<Sword>()),
                "<intent>take</intent><verb>take</verb><noun>lamp</noun><noun>sword</noun>", Names: ["lamp", "sword"]),
            new("switch the lamp on", ("the lamp is lit", _ => Repository.GetItem<Lantern>().IsOn), Act("activate", "lamp")),
            new("pull the rug aside", ("the rug has been moved", _ => Repository.GetItem<Rug>().HasBeenMovedAside), Act("move", "rug")),
            new("open the trap door", ("the trap door is open", _ => Repository.GetItem<TrapDoor>().IsOpen), Act("open", "trap door")),
            new("lick the trophy case", ("nothing changed: still in the living room, holding the lamp and the sword",
                    c => c.CurrentLocation is LivingRoom && c.HasItem<Lantern>() && c.HasItem<Sword>()),
                Act("lick", "trophy case"), NarratorAnswers: true),
            new("climb down into the cellar", In<Cellar>(), Move("down"))
        ]);

    /// <summary>
    ///     Planetfall from the tool room to waking Floyd: taking and dropping by name, doorways described rather
    ///     than named, switching on "the robot", and one thing the game has no answer for. Talking to Floyd is
    ///     not here: his replies come from the Lambda, which a script cannot stand in for.
    /// </summary>
    public static readonly Playthrough PlanetfallToolsAndFloyd = new("Planetfall: tool room to Floyd",
        new PlaythroughGame<PlanetfallGame, PlanetfallContext>(), context =>
        {
            // The script starts well after the opening, so the opening's countdown to the ship blowing up
            // must not be running under it.
            context.RemoveActor<Planetfall.Location.Feinstein.ExplosionCoordinator>();
            return Repository.GetLocation<ToolRoom>();
        },
        [
            new("pick up the pliers and the magnet", ("the player holds the pliers and the magnet",
                    c => c.HasItem<Pliers>() && c.HasItem<Magnet>()),
                "<intent>take</intent><verb>take</verb><noun>pliers</noun><noun>magnet</noun>", Names: ["pliers", "magnet"]),
            new("have a look at the flask", ("the flask is still in the tool room",
                    _ => Repository.GetItem<Flask>().CurrentLocation is ToolRoom), Act("examine", "flask")),
            new("put the magnet down", ("the player holds the pliers and not the magnet",
                    c => c.HasItem<Pliers>() && !c.HasItem<Magnet>()),
                "<intent>drop</intent><verb>drop</verb><noun>magnet</noun>", Names: ["magnet"]),
            new("leave by the northeast doorway", In<MechCorridorSouth>(), Move("north-east")),
            new("go through the doorway to the southeast", In<RobotShop>(), Move("south-east")),
            new("switch on the robot", ("Floyd is waking up", _ => Repository.GetItem<Floyd>().TurnOnCountdown < 3),
                Act("activate", "robot")),
            new("lick the wall", ("nothing changed: still in the robot shop, holding the pliers",
                    c => c.CurrentLocation is RobotShop && c.HasItem<Pliers>()), Act("lick", "wall"), NarratorAnswers: true),
            new("wait", In<RobotShop>()),
            new("wait", ("Floyd is awake", _ => Repository.GetItem<Floyd>().HasEverBeenOn)),
            new("walk back out to the northwest", In<MechCorridorSouth>(), Move("north-west"))
        ]);

    public static readonly Playthrough[] All = [ZorkOpening, PlanetfallToolsAndFloyd];

    /// <summary>Types every line and returns what failed: a checkpoint that does not hold, or prose that is broken.</summary>
    public async Task<List<string>> Play(IGameEngine game, bool gradeNarration)
    {
        game.Context.CurrentLocation = Start(game.Context);

        var failures = new List<string>();
        foreach (var step in Steps)
        {
            var reply = await game.GetResponse(step.Typed) ?? "";
            Console.WriteLine($"> {step.Typed}\n{reply.Trim()}\n");

            if (!step.Check.Holds(game.Context))
                failures.Add($"after '{step.Typed}': expected that {step.Check.What}. The game said: {reply.Trim()}");
            if (gradeNarration && step.NarratorAnswers)
                failures.AddRange(Prose.Problems(reply, 700).Select(p => $"after '{step.Typed}': {p}: {reply.Trim()}"));
        }

        return failures;
    }
}

/// <summary>
///     Proves, with no model, that every <see cref="Playthrough" /> can be played to the end: given the right
///     parse of each line, every checkpoint holds. So when the live run fails a checkpoint, a model read the
///     line wrongly, not the script.
/// </summary>
[TestFixture]
[NonParallelizable]
public class PlaythroughScriptTests
{
    /// <summary>Answers each line with the parse its step gives.</summary>
    private sealed class ScriptedParser(Playthrough playthrough) : IAIParser, IAITakeAndAndDropParser
    {
        private PlayStep Step(string input) =>
            playthrough.Steps.First(s => string.Equals(s.Means ?? s.Typed, input, StringComparison.OrdinalIgnoreCase) ||
                                         string.Equals(s.Typed, input, StringComparison.OrdinalIgnoreCase));

        public string LanguageModel => "scripted";

        public Task<IntentBase> AskTheAIParser(string input, string locationDescription, string sessionId) =>
            Task.FromResult(ParsingHelper.GetIntent(input, Step(input).Parse, null));

        public Task<string[]> GetListOfItemsToTake(string input, string locationDescription) =>
            Task.FromResult(Step(input).Names!);

        public Task<string[]> GetListOfItemsToDrop(string input, string inventoryDescription) =>
            Task.FromResult(Step(input).Names!);
    }

    /// <summary>The engine's own parser, with the pronouns filled in from the script instead of by a model.</summary>
    private sealed class ScriptedIntentParser(Playthrough playthrough, ScriptedParser parser, IGlobalCommandFactory commands)
        : IntentParser(parser, commands)
    {
        public override Task<string?> ResolvePronounsAsync(string input, string? lastInput, string? lastResponse) =>
            Task.FromResult(playthrough.Steps.FirstOrDefault(s => s.Typed == input)?.Means);
    }

    [SetUp]
    public void SetUp() => Repository.Reset();

    [TearDown]
    public void TearDown() => Repository.Reset();

    [TestCaseSource(typeof(Playthrough), nameof(Playthrough.All))]
    public async Task Should_ReachEveryCheckpoint_When_EveryLineIsReadCorrectly(object script)
    {
        var playthrough = (Playthrough)script;
        var narrator = new Mock<IGenerationClient>();
        narrator.Setup(n => n.GenerateNarration(It.IsAny<Request>(), It.IsAny<string>())).ReturnsAsync("NARRATOR");
        narrator.Setup(n => n.GenerateCompanionSpeech(It.IsAny<CompanionRequest>())).ReturnsAsync("FLOYD");
        var parser = new ScriptedParser(playthrough);
        var game = playthrough.Game.Scripted(parser,
            commands => new ScriptedIntentParser(playthrough, parser, commands), narrator.Object);
        KeepFloydStill();

        (await playthrough.Play(game, gradeNarration: false)).Should().BeEmpty();

        var narrated = playthrough.Steps.Count(s => s.NarratorAnswers);
        narrator.Verify(n => n.GenerateNarration(It.IsAny<Request>(), It.IsAny<string>()), Times.Exactly(narrated),
            "only the lines marked as the narrator's should reach the narrator");
    }

    // Floyd rolls dice every turn. Here he never wanders and never speaks up, so the proof is the same each run.
    private static void KeepFloydStill()
    {
        var chooser = new Mock<IRandomChooser>();
        chooser.Setup(c => c.RollDice(It.IsAny<int>())).Returns(2);
        chooser.Setup(c => c.RollDiceSuccess(It.IsAny<int>())).Returns(false);
        chooser.Setup(c => c.Choose(It.IsAny<List<string>>())).Returns((List<string> items) => items[0]);
        Repository.GetItem<Floyd>().Chooser = chooser.Object;
    }

    [Test]
    public void Should_GiveTheParserSomethingToRead()
    {
        // A script of lines the game reads itself ("n", "look") would cost nothing and test no model.
        foreach (var playthrough in Playthrough.All)
            playthrough.Steps.Count(s => s.Parse is not null).Should().BeGreaterThanOrEqualTo(7, playthrough.Name);
    }
}

/// <summary>
///     A short game with every model live, as production runs it: the command parser, Jev for pronouns and
///     for what to take or drop (with the GPT parsers behind it), and the narrator under the game's real
///     prompt. Checked by the state of the game after each line, never by wording, so a model may phrase
///     things however it likes and still pass. About fifteen parser calls and thirty Jev calls a game.
///     Floyd is left to chance, as in a real game: he may speak or wander, and no checkpoint depends on him
///     once he is awake.
/// </summary>
[TestFixture]
[Explicit("Plays a game with every model live: about 20 OpenAI calls and 30 Jev calls a game")]
[NonParallelizable]
public class LivePlaythroughTests
{
    [SetUp]
    public void SetUp() => Repository.Reset();

    [TearDown]
    public void TearDown() => Repository.Reset();

    [TestCaseSource(typeof(Playthrough), nameof(Playthrough.All))]
    public async Task Should_ReachEveryCheckpoint(object script)
    {
        var playthrough = (Playthrough)script;
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set: production has Jev, so a run without it is not the game players get.");
        var jev = new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, () => Task.FromResult<string?>(key));
        var game = await playthrough.Game.Live(jev);

        var failures = await playthrough.Play(game, gradeNarration: true);

        failures.Should().BeEmpty();
    }
}
