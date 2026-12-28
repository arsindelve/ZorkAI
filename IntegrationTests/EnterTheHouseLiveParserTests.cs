using ChatLambda;
using CloudWatch;
using CloudWatch.Model;
using GameEngine;
using GameEngine.Item;
using Model.AIGeneration;
using Model.AIParsing;
using Model.Interface;
using Moq;
using ZorkAI.OpenAI;
using ZorkOne;
using ZorkOne.GlobalCommand;
using ZorkOne.Item;
using ZorkOne.Location;

namespace IntegrationTests;

/// <summary>
///     End to end against the live command parser: from Behind House, every natural way of entering the
///     house lands in the Kitchen when the window is open, whatever shape the model answers in today. The
///     shapes themselves are pinned deterministically in ZorkOne.Tests (KitchenWindowTests); this is the
///     check that the model hasn't found a new one.
/// </summary>
[TestFixture]
[Explicit("Calls the live OpenAI command parser")]
[NonParallelizable]
public class EnterTheHouseLiveParserTests
{
    // Every engine below also resets the Repository as it is built; these keep each case from seeing
    // the singletons another fixture left behind, and leave none behind for the next.
    [SetUp]
    public void SetUp() => Repository.Reset();

    [TearDown]
    public void TearDown() => Repository.Reset();

    private static GameEngine<ZorkI, ZorkIContext> BehindTheHouse(bool windowOpen)
    {
        var conversation = new Mock<IParseConversation>();
        conversation.Setup(c => c.ParseAsync(It.IsAny<string>())).ReturnsAsync((false, string.Empty));

        var narrator = new Mock<IGenerationClient>();
        narrator.Setup(n => n.IsDisabled).Returns(true);

        var engine = new GameEngine<ZorkI, ZorkIContext>(
            new IntentParser(new OpenAIParser(null), new ZorkOneGlobalCommandFactory()),
            narrator.Object, Mock.Of<IAITakeAndAndDropParser>(), conversation.Object, Mock.Of<ISecretsManager>(),
            turnLogger: Mock.Of<ICloudWatchLogger<TurnLog>>(),
            itemProcessorFactory: new ItemProcessorFactory(Mock.Of<IAITakeAndAndDropParser>()),
            startingWorld: StartingWorld.Bare);

        engine.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
        Repository.GetItem<KitchenWindow>().IsOpen = windowOpen;
        return engine;
    }

    private static readonly string[] Phrasings =
    [
        "enter the house", "go into the house", "go in", "in", "west", "go through the window", "enter window",
        "climb through the window", "enter the house through the window", "use the window to go into the house",
        "get in the house through the window", "climb through the kitchen window", "climb in the window"
    ];

    [TestCaseSource(nameof(Phrasings))]
    public async Task Should_EndUpInTheKitchen_When_TheWindowIsOpen(string input)
    {
        var engine = BehindTheHouse(windowOpen: true);

        var response = await engine.GetResponse(input);

        engine.Context.CurrentLocation.Should().BeOfType<Kitchen>(response);
    }

    [TestCaseSource(nameof(Phrasings))]
    public async Task Should_StayOutside_When_TheWindowIsClosed(string input)
    {
        var engine = BehindTheHouse(windowOpen: false);

        var response = await engine.GetResponse(input);

        engine.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
        response.Should().Contain("closed");
    }

    [TestCase("go into the house")]
    [TestCase("enter the house")]
    public async Task Should_StayInTheKitchen_When_GoingIntoTheHouseFromInside(string input)
    {
        var engine = BehindTheHouse(windowOpen: true);
        engine.Context.CurrentLocation = Repository.GetLocation<Kitchen>();

        var response = await engine.GetResponse(input);

        engine.Context.CurrentLocation.Should().BeOfType<Kitchen>(response);
        response.Should().Contain("already in the");
    }

    [Test]
    public async Task Should_DescribeTheKitchen_AndStayPut_When_LookingThroughTheWindow()
    {
        var engine = BehindTheHouse(windowOpen: true);

        var response = await engine.GetResponse("look through the window");

        engine.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
        response.Should().Contain("kitchen");
    }
}
