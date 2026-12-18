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
    private static GameEngine<ZorkI, ZorkIContext> BehindTheHouse(bool windowOpen)
    {
        var conversation = new Mock<IParseConversation>();
        conversation.Setup(c => c.ParseAsync(It.IsAny<string>())).ReturnsAsync((false, string.Empty));

        var narrator = new Mock<IGenerationClient>();
        narrator.Setup(n => n.IsDisabled).Returns(true);

        Repository.Reset();
        var engine = new GameEngine<ZorkI, ZorkIContext>(
            new ItemProcessorFactory(Mock.Of<IAITakeAndAndDropParser>()),
            new IntentParser(new OpenAIParser(null), new ZorkOneGlobalCommandFactory()),
            narrator.Object, Mock.Of<ISecretsManager>(), Mock.Of<ICloudWatchLogger<TurnLog>>(),
            conversation.Object);

        engine.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
        Repository.GetItem<KitchenWindow>().IsOpen = windowOpen;
        return engine;
    }

    private static readonly string[] Phrasings =
    [
        "enter the house", "go into the house", "go in", "in", "west", "go through the window", "enter window",
        "climb through the window", "enter the house through the window", "use the window to go into the house",
        "get in the house through the window"
    ];

    [TestCaseSource(nameof(Phrasings))]
    public async Task WindowOpen_EndsUpInTheKitchen(string input)
    {
        var engine = BehindTheHouse(windowOpen: true);

        var response = await engine.GetResponse(input);

        engine.Context.CurrentLocation.Should().BeOfType<Kitchen>(response);
    }

    [TestCaseSource(nameof(Phrasings))]
    public async Task WindowClosed_StaysOutside(string input)
    {
        var engine = BehindTheHouse(windowOpen: false);

        var response = await engine.GetResponse(input);

        engine.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
        response.Should().Contain("closed");
    }

    [TestCase("go into the house")]
    [TestCase("enter the house")]
    public async Task FromTheKitchen_GoingIntoTheHouse_StaysPut(string input)
    {
        var engine = BehindTheHouse(windowOpen: true);
        engine.Context.CurrentLocation = Repository.GetLocation<Kitchen>();

        var response = await engine.GetResponse(input);

        engine.Context.CurrentLocation.Should().BeOfType<Kitchen>(response);
        response.Should().Contain("already in the");
    }

    [Test]
    public async Task LookThroughTheWindow_Looks()
    {
        var engine = BehindTheHouse(windowOpen: true);

        var response = await engine.GetResponse("look through the window");

        engine.Context.CurrentLocation.Should().BeOfType<BehindHouse>(response);
        response.Should().Contain("kitchen");
    }
}
