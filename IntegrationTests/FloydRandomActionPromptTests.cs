using GameEngine;
using GameEngine.Location;
using IntegrationTests.Evals;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Interface;
using Moq;
using Planetfall;
using Planetfall.Item.Kalamontee.Mech.FloydPart;
using Planetfall.Location.Kalamontee;
using Planetfall.Location.Kalamontee.Admin;
using Planetfall.Location.Kalamontee.Mech;
using Planetfall.Location.Kalamontee.Tower;
using Planetfall.Location.Lawanda;
using ZorkAI.Jev;
using ZorkAI.OpenAI;
using PhysicalPlant = Planetfall.Location.Kalamontee.Mech.PhysicalPlant;

namespace IntegrationTests;

/// <summary>
///     One of the things Floyd does when idle, and a dice roll that picks it. Floyd speaks on a 1 in 12; a
///     second roll out of 100 then chooses between a canned line from the original game and five prompts.
/// </summary>
/// <param name="Name">The bucket, as the tests name it.</param>
/// <param name="Roll">A value of the roll out of 100 that lands in this bucket.</param>
/// <param name="Seeds">The key of the bucket's seeds in <see cref="FloydPrompts.Seeds" />, or null for the canned lines.</param>
internal sealed record FloydIdleBucket(string Name, int Roll, string? Seeds)
{
    public override string ToString() => Name;

    public static readonly FloydIdleBucket[] All =
    [
        new("OriginalGameLine", 1, null),
        new("NonSequiturDialog", 50, "non_sequitur_dialog"),
        new("DoSomethingSmall", 60, "do_something_small"),
        new("HappySayAndDoSomething", 75, "happy_say_and_do"),
        new("NonSequiturReflection", 90, "non_sequitur_reflection"),
        new("MelancholyNonSequitur", 100, "melancholy")
    ];

    public static IEnumerable<FloydIdleBucket> Generated => All.Where(b => b.Seeds is not null);

    /// <summary>A chooser that makes Floyd speak this turn, from this bucket, with the first seed or line of its list.</summary>
    public IRandomChooser Chooser()
    {
        var chooser = new Mock<IRandomChooser>();
        chooser.Setup(r => r.RollDice(12)).Returns(1);
        chooser.Setup(r => r.RollDice(100)).Returns(Roll);
        chooser.Setup(r => r.RollDiceSuccess(It.IsAny<int>())).Returns(false);
        chooser.Setup(r => r.Choose(It.IsAny<List<string>>())).Returns((List<string> items) => items[0]);
        return chooser.Object;
    }

    /// <summary>Floyd, switched on and idle beside the player in the room <paramref name="room" /> finds.</summary>
    public static (Floyd Floyd, PlanetfallContext Context) FloydIn(Func<LocationBase> room)
    {
        // The context first: creating it starts the world over, which would orphan a room found before it.
        var context = new PlanetfallContext();
        var location = room();
        context.CurrentLocation = location;
        var floyd = Repository.GetItem<Floyd>();
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.TurnOnCountdown = 0;
        location.ItemPlacedHere(floyd);
        return (floyd, context);
    }
}

/// <summary>
///     Proves, without a model, that each <see cref="FloydIdleBucket" /> really reaches the prompt it names.
///     The live fixture below once mocked a dice roll Floyd no longer makes: every case printed a blank line,
///     passed, and never called the model.
/// </summary>
[TestFixture]
[NonParallelizable]
public class FloydIdleBucketTests
{
    [SetUp]
    public void SetUp() => Repository.Reset();

    [TearDown]
    public void TearDown() => Repository.Reset();

    [TestCaseSource(typeof(FloydIdleBucket), nameof(FloydIdleBucket.Generated))]
    public async Task Should_SendTheBucketsPrompt_When_TheRollLandsInIt(object bucket)
    {
        var idle = (FloydIdleBucket)bucket;
        var (floyd, context) = FloydIdleBucket.FloydIn(Repository.GetLocation<RobotShop>);
        floyd.Chooser = idle.Chooser();
        CompanionRequest? sent = null;
        var client = new Mock<IGenerationClient>();
        client.Setup(c => c.GenerateCompanionSpeech(It.IsAny<CompanionRequest>()))
            .Callback<CompanionRequest>(r => sent = r)
            .ReturnsAsync("Floyd does a small thing.");

        var result = await floyd.Act(context, client.Object);

        result.Should().Contain("Floyd does a small thing.");
        sent.Should().NotBeNull("the roll should reach a prompt that calls the model");
        // Each bucket has seeds of its own, and the chooser picks the first: the seed says which bucket it was.
        sent!.UserMessage.Should().Contain(FloydPrompts.Seeds[idle.Seeds!][0]);
    }

    [Test]
    public async Task Should_SayALineFromTheOriginalGame_WithoutTheModel_When_TheRollIsLow()
    {
        var (floyd, context) = FloydIdleBucket.FloydIn(Repository.GetLocation<RobotShop>);
        floyd.Chooser = FloydIdleBucket.All[0].Chooser();
        var client = new Mock<IGenerationClient>(MockBehavior.Strict);

        var result = await floyd.Act(context, client.Object);

        result.Should().Be(FloydConstants.RandomActions[0]);
    }
}

/// <summary>
///     Live samples of what Floyd says when idle, one per prompt and room (<see cref="AiModels.CompanionSpeech" />).
///     Voice cannot be asserted, so every reply is printed (look for "EVAL floyd idle") for a person to read;
///     a case fails only on what is plainly broken, and the judge's answers are recorded as scores.
/// </summary>
[TestFixture]
[Explicit("Calls OpenAI: needs OPEN_AI_KEY")]
[NonParallelizable]
public class FloydRandomActionPromptTests
{
    /// <summary>An idle remark is a line or two. Past this it is a monologue.</summary>
    private const int MaxCharacters = 600;

    private static readonly IJevClient? Judge = Prose.LiveJudge();

    // Fixed rooms, not random ones: a case must mean the same thing in every run to be compared with the last.
    private static readonly (string Name, Func<LocationBase> Get)[] Rooms =
    [
        ("RobotShop", () => Repository.GetLocation<RobotShop>()),
        ("MessHall", () => Repository.GetLocation<MessHall>()),
        ("ObservationDeck", () => Repository.GetLocation<ObservationDeck>()),
        ("Library", () => Repository.GetLocation<Library>()),
        ("PhysicalPlant", () => Repository.GetLocation<PhysicalPlant>()),
        ("ComputerRoom", () => Repository.GetLocation<ComputerRoom>())
    ];

    /// <summary>Each prompt in two rooms: ten calls. The rooms rotate so every room is used.</summary>
    public static IEnumerable<TestCaseData> Cases()
    {
        var next = 0;
        foreach (var bucket in FloydIdleBucket.Generated)
            for (var sample = 0; sample < 2; sample++)
            {
                var room = Rooms[next++ % Rooms.Length];
                yield return new TestCaseData(bucket, room.Get).SetName($"FloydIdle_{bucket.Name}_{room.Name}");
            }
    }

    [SetUp]
    public void Setup()
    {
        Repository.Reset();
    }

    [TestCaseSource(nameof(Cases))]
    public async Task Floyd_SaysSomethingIdle(object bucket, Func<LocationBase> room)
    {
        var idle = (FloydIdleBucket)bucket;
        var (floyd, context) = FloydIdleBucket.FloydIn(room);
        floyd.Chooser = idle.Chooser();

        var result = await floyd.Act(context, new ChatGPTClient(null));

        Console.WriteLine($"EVAL floyd idle [{idle.Name}] [{context.CurrentLocation.Name}] {result}");

        Prose.ShouldBeSound(result, MaxCharacters);
        await Prose.Judge(Judge,
            new ProseSituation("floyd idle", context.CurrentLocation.Name, idle.Name, ActionFailed: false), result);
    }
}
