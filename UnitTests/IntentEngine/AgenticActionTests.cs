using CloudWatch.Model;
using GameEngine;
using GameEngine.Diagnostics;
using GameEngine.IntentEngine;
using GameEngine.Item;
using Model.AIGeneration.Requests;
using Model.AIParsing;
using Model.Intent;
using Model.Interface;

namespace UnitTests.IntentEngine;

/// <summary>
/// Issue #136: the agentic fall-through narrator ("narrator with hands"). These deterministic tests
/// prove the ENGINE honors whatever the mocked <see cref="IAgenticActionParser" /> seam returns, fires
/// the seam only behind the inventory gate, and never consults it for commands the game already
/// models. The narrator's own judgment (grounding, plausibility) is proven separately by the
/// [Explicit] prompt-correctness tests in IntegrationTests.
/// </summary>
public class AgenticActionTests
{
    private static void SeamReturns(EngineTestsBaseAccess test, string narration, params AgenticToolCall[] tools)
    {
        test.Seam
            .Setup(s => s.Resolve(It.IsAny<AgenticActionRequest>()))
            .ReturnsAsync(new AgenticActionResult(narration, tools));
    }

    /// <summary>Lets the static helper reach the protected seam mock of each nested fixture.</summary>
    public abstract class EngineTestsBaseAccess : EngineTestsBase
    {
        internal Mock<IAgenticActionParser> Seam => AgenticActionParser;

        internal void ParserReturns(string input, IntentBase intent)
        {
            Mock.Get(Parser)
                .Setup(s => s.DetermineComplexIntentType(input, It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(intent);
        }

        internal static SimpleIntent Simple(string verb, string noun, string input) =>
            new() { Verb = verb, Noun = noun, OriginalInput = input };

        internal static MultiNounIntent Multi(string verb, string nounOne, string preposition, string nounTwo,
            string input) =>
            new()
            {
                Verb = verb, NounOne = nounOne, NounTwo = nounTwo, Preposition = preposition,
                OriginalInput = input
            };
    }

    /// <summary>Hook A: a single-noun creative verb on a held item.</summary>
    [TestFixture]
    public class SingleNounHook : EngineTestsBaseAccess
    {
        [Test]
        public async Task Should_DropTheItemIntoTheRoom_When_TheSeamAsksForDrop()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var leaflet = Repository.GetItem<Leaflet>();
            target.Context.Take(leaflet);
            ParserReturns("throw the leaflet in the air", Simple("throw", "leaflet", "throw the leaflet in the air"));
            SeamReturns(this, "It flutters back down to the ground.", new AgenticToolCall(AgenticTool.Drop, "leaflet"));

            var response = await target.GetResponse("throw the leaflet in the air");

            response.Should().Contain("It flutters back down to the ground.");
            target.Context.Items.Should().NotContain(leaflet);
            Repository.GetLocation<WestOfHouse>().Items.Should().Contain(leaflet);
        }

        [Test]
        public async Task Should_RemoveTheItemFromTheWorld_When_TheSeamAsksForDestroy()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var leaflet = Repository.GetItem<Leaflet>();
            target.Context.Take(leaflet);
            ParserReturns("tear up the leaflet", Simple("tear", "leaflet", "tear up the leaflet"));
            SeamReturns(this, "You shred it to confetti.", new AgenticToolCall(AgenticTool.Destroy, "leaflet"));

            var response = await target.GetResponse("tear up the leaflet");

            response.Should().Contain("You shred it to confetti.");
            target.Context.Items.Should().NotContain(leaflet);
            Repository.GetItem<Leaflet>().CurrentLocation.Should().BeNull();
        }

        [Test]
        public async Task Should_ShowTheSnarkAndChangeNothing_When_TheToolListIsEmpty()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var leaflet = Repository.GetItem<Leaflet>();
            target.Context.Take(leaflet);
            ParserReturns("throw the leaflet in the river",
                Simple("throw", "leaflet", "throw the leaflet in the river"));
            SeamReturns(this, "What river? You flail at empty air.");

            var response = await target.GetResponse("throw the leaflet in the river");

            response.Should().Contain("What river? You flail at empty air.");
            target.Context.Items.Should().Contain(leaflet);
            Repository.GetItem<Leaflet>().CurrentLocation.Should().Be(target.Context);
        }

        [Test]
        public async Task Should_NeverConsultTheSeam_When_TheGameModelsTheCommand()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var leaflet = Repository.GetItem<Leaflet>();
            target.Context.Take(leaflet);
            ParserReturns("drop the leaflet", Simple("drop", "leaflet", "drop the leaflet"));

            var response = await target.GetResponse("drop the leaflet");

            response.Should().Contain("Dropped");
            target.Context.Items.Should().NotContain(leaflet);
            Seam.Verify(s => s.Resolve(It.IsAny<AgenticActionRequest>()), Times.Never);
        }

        [Test]
        public async Task Should_PassTheGroundingInputsToTheSeam_When_ItIsConsulted()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            target.Context.Take(Repository.GetItem<Leaflet>());
            target.Context.SystemPromptAddendum = "You narrate Zork.";
            ParserReturns("tear up the leaflet", Simple("tear", "leaflet", "tear up the leaflet"));

            AgenticActionRequest? seen = null;
            Seam.Setup(s => s.Resolve(It.IsAny<AgenticActionRequest>()))
                .Callback((AgenticActionRequest request) => seen = request)
                .ReturnsAsync(new AgenticActionResult("Confetti.", [new AgenticToolCall(AgenticTool.Destroy, "leaflet")]));

            await target.GetResponse("tear up the leaflet");

            seen!.PlayerInput.Should().Contain("tear up the leaflet");
            seen.InventoryDescription.Should().ContainEquivalentOf("leaflet");
            seen.LocationDescription.Should().ContainEquivalentOf("white house");
            seen.SystemPromptAddendum.Should().Be("You narrate Zork.");
        }

        [Test]
        public async Task Should_FallBackToNarrationOnly_When_TheSeamThrows()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var leaflet = Repository.GetItem<Leaflet>();
            target.Context.Take(leaflet);
            ParserReturns("tear up the leaflet", Simple("tear", "leaflet", "tear up the leaflet"));
            Seam.Setup(s => s.Resolve(It.IsAny<AgenticActionRequest>()))
                .ThrowsAsync(new InvalidOperationException("OpenAI is down"));
            Client.Setup(s => s.GenerateNarration(It.IsAny<VerbHasNoEffectOperationRequest>(), It.IsAny<string>()))
                .ReturnsAsync("Nothing happens.");

            var response = await target.GetResponse("tear up the leaflet");

            response.Should().Contain("Nothing happens.");
            target.Context.Items.Should().Contain(leaflet);
        }

        [Test]
        public async Task Should_NeverConsultTheSeam_When_GeneratedResponsesAreDisabled()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var leaflet = Repository.GetItem<Leaflet>();
            target.Context.Take(leaflet);
            Client.Setup(c => c.IsDisabled).Returns(true);
            ParserReturns("tear up the leaflet", Simple("tear", "leaflet", "tear up the leaflet"));
            SeamReturns(this, "You shred it to confetti.", new AgenticToolCall(AgenticTool.Destroy, "leaflet"));

            await target.GetResponse("tear up the leaflet");

            Seam.Verify(s => s.Resolve(It.IsAny<AgenticActionRequest>()), Times.Never);
            target.Context.Items.Should().Contain(leaflet);
        }

        [Test]
        public async Task Should_IgnoreTheTool_When_ItTargetsAHeldItemThePlayerNeverNamed()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var leaflet = Repository.GetItem<Leaflet>();
            var lantern = Repository.GetItem<Lantern>();
            target.Context.Take(leaflet);
            target.Context.Take(lantern);
            ParserReturns("tear up the leaflet", Simple("tear", "leaflet", "tear up the leaflet"));
            SeamReturns(this, "The lamp crumples.", new AgenticToolCall(AgenticTool.Destroy, "lamp"));

            var response = await target.GetResponse("tear up the leaflet");

            response.Should().NotContain("The lamp crumples.");
            target.Context.Items.Should().Contain(lantern);
            target.Context.Items.Should().Contain(leaflet);
        }

        [Test]
        public async Task Should_StopTheItemsTimer_When_ALitTimedItemIsDestroyed()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var lantern = Repository.GetItem<Lantern>();
            target.Context.Take(lantern);
            lantern.IsOn = true;
            target.Context.RegisterActor(lantern);
            ParserReturns("smash the lantern", Simple("smash", "lantern", "smash the lantern"));
            SeamReturns(this, "It bursts into brass shrapnel.", new AgenticToolCall(AgenticTool.Destroy, "lantern"));

            await target.GetResponse("smash the lantern");

            lantern.CurrentLocation.Should().BeNull();
            target.Context.Actors.Should().NotContain(lantern);
        }

        [Test]
        public async Task Should_RefuseToDestroyAContainer_When_ItStillHoldsSomething()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var sack = Repository.GetItem<BrownSack>();
            target.Context.Take(sack);
            var garlic = Repository.GetItem<Garlic>();
            sack.ItemPlacedHere(garlic);
            ParserReturns("rip up the sack", Simple("rip", "sack", "rip up the sack"));
            SeamReturns(this, "You tear it to rags.", new AgenticToolCall(AgenticTool.Destroy, "sack"));

            var response = await target.GetResponse("rip up the sack");

            response.Should().Contain("empty the sack first");
            response.Should().NotContain("rags");
            target.Context.Items.Should().Contain(sack);
            garlic.CurrentLocation.Should().Be(sack);
        }

        [Test]
        public async Task Should_LetTheMechanicMessageWin_When_DroppingInASpecialDropLocation()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var leaflet = Repository.GetItem<Leaflet>();
            target.Context.Take(leaflet);
            var lantern = Repository.GetItem<Lantern>();
            target.Context.Take(lantern);
            lantern.IsOn = true;
            target.Context.CurrentLocation = Repository.GetLocation<Chasm>();
            ParserReturns("throw the leaflet in the air", Simple("throw", "leaflet", "throw the leaflet in the air"));
            SeamReturns(this, "It flutters back down to the ground at your feet.",
                new AgenticToolCall(AgenticTool.Drop, "leaflet"));

            var response = await target.GetResponse("throw the leaflet in the air");

            response.Should().Contain("drops out of sight and into the chasm");
            response.Should().NotContain("flutters back down");
            Repository.GetItem<Leaflet>().CurrentLocation.Should().BeNull();
        }

        [Test]
        public async Task Should_NameEveryItem_When_ASpecialDropSharesATurnWithADestroy()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var leaflet = Repository.GetItem<Leaflet>();
            var lantern = Repository.GetItem<Lantern>();
            var garlic = Repository.GetItem<Garlic>();
            target.Context.Take(leaflet);
            target.Context.Take(garlic);
            target.Context.Take(lantern);
            lantern.IsOn = true;
            target.Context.CurrentLocation = Repository.GetLocation<Chasm>();
            const string input = "throw the leaflet in the air and crush the garlic";
            ParserReturns(input, Simple("throw", "leaflet", input));
            SeamReturns(this, "Paper flutters; garlic squishes.",
                new AgenticToolCall(AgenticTool.Drop, "leaflet"),
                new AgenticToolCall(AgenticTool.Destroy, "garlic"));

            var response = await target.GetResponse(input);

            response.Should().Contain("drops out of sight and into the chasm");
            response.Should().Contain("garlic: Destroyed.");
            garlic.CurrentLocation.Should().BeNull();
        }

        [Test]
        public async Task Should_SayAnIgnoredTargetDidNotHappen_When_AnotherToolApplied()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var leaflet = Repository.GetItem<Leaflet>();
            target.Context.Take(leaflet);
            const string input = "tear up the leaflet and the map";
            ParserReturns(input, Simple("tear", "leaflet", input));
            SeamReturns(this, "You shred both to confetti.",
                new AgenticToolCall(AgenticTool.Destroy, "leaflet"),
                new AgenticToolCall(AgenticTool.Destroy, "map"));

            var response = await target.GetResponse(input);

            response.Should().NotContain("You shred both to confetti.");
            response.Should().Contain("Destroyed.");
            response.Should().Contain("map: You don't have that!");
            leaflet.CurrentLocation.Should().BeNull();
        }
    }

    /// <summary>Hook B: a multi-noun action whose first noun is held.</summary>
    [TestFixture]
    public class MultiNounHook : EngineTestsBaseAccess
    {
        [Test]
        public async Task Should_DestroyTheHeldItem_When_TheDestinationIsNotAnItem()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var sword = Repository.GetItem<Sword>();
            target.Context.Take(sword);
            ParserReturns("throw the sword into the chasm",
                Multi("throw", "sword", "into", "chasm", "throw the sword into the chasm"));
            SeamReturns(this, "It tumbles end over end into the dark and is gone.",
                new AgenticToolCall(AgenticTool.Destroy, "sword"));

            var response = await target.GetResponse("throw the sword into the chasm");

            response.Should().Contain("It tumbles end over end into the dark and is gone.");
            target.Context.Items.Should().NotContain(sword);
            Repository.GetItem<Sword>().CurrentLocation.Should().BeNull();
        }

        [Test]
        public async Task Should_DestroyTheHeldItem_When_TheDestinationIsOnlyScenery()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            target.Context.Take(Repository.GetItem<Sword>());
            ParserReturns("throw the sword at the house",
                Multi("throw", "sword", "at", "house", "throw the sword at the house"));
            SeamReturns(this, "It clatters off the boarded door and shatters.",
                new AgenticToolCall(AgenticTool.Destroy, "sword"));

            var response = await target.GetResponse("throw the sword at the house");

            response.Should().Contain("It clatters off the boarded door and shatters.");
            Repository.GetItem<Sword>().CurrentLocation.Should().BeNull();
        }

        [Test]
        public async Task Should_ApplyTheTool_When_BothNounsAreRealButNothingHandledIt()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var sword = Repository.GetItem<Sword>();
            target.Context.Take(sword);
            ParserReturns("throw the sword at the mailbox",
                Multi("throw", "sword", "at", "mailbox", "throw the sword at the mailbox"));
            SeamReturns(this, "It bounces off the little door and lands at your feet.",
                new AgenticToolCall(AgenticTool.Drop, "sword"));

            var response = await target.GetResponse("throw the sword at the mailbox");

            response.Should().Contain("It bounces off the little door and lands at your feet.");
            target.Context.Items.Should().NotContain(sword);
            Repository.GetLocation<WestOfHouse>().Items.Should().Contain(sword);
        }

        [Test]
        public async Task Should_NeverConsultTheSeam_When_TheNounIsNotInInventory()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            var sword = Repository.GetItem<Sword>();
            Repository.GetLocation<WestOfHouse>().ItemPlacedHere(sword);
            ParserReturns("throw the sword in the river",
                Multi("throw", "sword", "in", "river", "throw the sword in the river"));
            Client.Setup(s => s.GenerateNarration(It.IsAny<MissingSecondNounMultiNounOperationRequest>(),
                    It.IsAny<string>()))
                .ReturnsAsync("There is no river here.");

            var response = await target.GetResponse("throw the sword in the river");

            response.Should().Contain("There is no river here.");
            Seam.Verify(s => s.Resolve(It.IsAny<AgenticActionRequest>()), Times.Never);
            Repository.GetLocation<WestOfHouse>().Items.Should().Contain(sword);
        }

        [Test]
        public async Task Should_DestroyTheKnifeThePlayerNamed_When_TheSeamGivesABareNoun()
        {
            // Issue #536's trap: a bare "knife" re-resolved loosely lands on whichever knife comes first.
            var target = GetTarget(Mock.Of<IIntentParser>());
            var nasty = Repository.GetItem<NastyKnife>();
            var rusty = Repository.GetItem<RustyKnife>();
            target.Context.Take(nasty);
            target.Context.Take(rusty);
            ParserReturns("throw the rusty knife into the chasm",
                Multi("throw", "rusty knife", "into", "chasm", "throw the rusty knife into the chasm"));
            SeamReturns(this, "Gone.", new AgenticToolCall(AgenticTool.Destroy, "knife"));

            await target.GetResponse("throw the rusty knife into the chasm");

            rusty.CurrentLocation.Should().BeNull();
            target.Context.Items.Should().Contain(nasty);
        }
    }

    /// <summary>The turn log (issue #578) and narrator plumbing around the seam.</summary>
    [TestFixture]
    public class Diagnostics : EngineTestsBaseAccess
    {
        private (SimpleInteractionEngine Engine, IContext Context) SimpleEngine()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            target.Context.Take(Repository.GetItem<Leaflet>());
            return (new SimpleInteractionEngine(new ItemProcessorFactory(TakeAndDropParser.Object, Seam.Object)),
                target.Context);
        }

        [Test]
        public async Task Should_RecordTheDeflectionPath_When_TheSeamOnlyTalks()
        {
            var (engine, context) = SimpleEngine();
            SeamReturns(this, "What river?");

            await engine.Process(Simple("throw", "leaflet", "throw the leaflet in the river"), context, Client.Object);

            engine.TerminalPath.Should().Be(TurnTerminalPath.NoMatchingVerbForNounInInventory);
        }

        [Test]
        public async Task Should_RecordHandled_When_TheSeamChangedTheWorld()
        {
            var (engine, context) = SimpleEngine();
            SeamReturns(this, "Confetti.", new AgenticToolCall(AgenticTool.Destroy, "leaflet"));

            await engine.Process(Simple("tear", "leaflet", "tear up the leaflet"), context, Client.Object);

            engine.TerminalPath.Should().Be(TurnTerminalPath.Handled);
        }

        [Test]
        public async Task Should_RecordTheMultiNounDeflectionPath_When_TheSeamOnlyTalks()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            target.Context.Take(Repository.GetItem<Sword>());
            var engine = new MultiNounEngine(new ItemProcessorFactory(TakeAndDropParser.Object, Seam.Object));
            SeamReturns(this, "What chasm?");

            await engine.Process(Multi("throw", "sword", "into", "chasm", "throw the sword into the chasm"),
                target.Context, Client.Object);

            engine.TerminalPath.Should().Be(TurnTerminalPath.MultiNounSecondNounMissing);
        }

        [Test]
        public async Task Should_RecordALeakAndPassRecentTurns_When_TheSeamAnswers()
        {
            var target = GetTarget(Mock.Of<IIntentParser>());
            target.Context.Take(Repository.GetItem<Leaflet>());
            Client.Setup(c => c.LastFiveInputOutputs).Returns([("look", "West of House", false)]);
            var leaks = new LeakRecordingGenerationClient(Client.Object, () => ("tear up the leaflet", "West of House"));
            AgenticActionRequest? seen = null;
            Seam.Setup(s => s.Resolve(It.IsAny<AgenticActionRequest>()))
                .Callback((AgenticActionRequest request) => seen = request)
                .ReturnsAsync(new AgenticActionResult("Not today.", []));

            await AgenticActionHandler.TryResolveAgenticAction("tear up the leaflet", "leaflet", target.Context,
                new ItemProcessorFactory(TakeAndDropParser.Object, Seam.Object), leaks, null);

            leaks.Leaks.Should().ContainSingle(l => l.RequestType == nameof(AgenticActionNarrationRequest));
            seen!.RecentTurns.Should().ContainSingle(t => t.Input == "look");
        }
    }
}
