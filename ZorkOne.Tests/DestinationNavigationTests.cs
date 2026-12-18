using Model;
using FluentAssertions;
using GameEngine;
using ZorkOne.GlobalCommand;
using GameEngine.IntentEngine;
using Model.AIGeneration;
using Model.Intent;
using Model.Interface;
using Moq;
using ZorkOne.Item;
using ZorkOne.Location;
using ZorkOne.Location.ForestLocation;
using ZorkOne.Location.MazeLocation;

namespace ZorkOne.Tests;

/// <summary>
/// Issue #268 — destination-based navigation. The player names a ROOM and, if it is a direct exit of
/// the room they are standing in, the engine walks there in one move (reusing all the normal movement
/// gating). Naming an unreachable room is refused, not teleported.
/// </summary>
public class DestinationNavigationTests : EngineTestsBase
{
    [TestFixture]
    public class TheResolver : EngineTestsBase
    {
        [Test]
        public void ResolveAllAdjacent_FindsTheAdjacentRoomByName()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var matches = DestinationNavigation.ResolveAllAdjacent("the kitchen", target.Context);

            matches.Should().HaveCount(1);
            matches[0].Room.Should().BeOfType<Kitchen>();
        }

        [Test]
        public void ResolveAllAdjacent_DedupesARoomReachableViaTwoExits()
        {
            // Behind House reaches the Kitchen via BOTH "west" and "in". That is one logical
            // destination, so it must resolve to a single match — never a false "which one?".
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            var matches = DestinationNavigation.ResolveAllAdjacent("kitchen", target.Context);

            matches.Should().HaveCount(1);
        }

        [Test]
        public void ResolveAllAdjacent_MatchesEvenWhenTheExitIsGated()
        {
            // A closed window still "leads to" the kitchen; we match it so MoveEngine can later report
            // the closed-window message rather than the resolver pretending the room isn't there.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = false;

            var matches = DestinationNavigation.ResolveAllAdjacent("kitchen", target.Context);

            matches.Should().HaveCount(1);
            matches[0].Room.Should().BeOfType<Kitchen>();
        }

        [TestCase("window")]
        [TestCase("the window")]
        public void ResolveAllAdjacent_TheDoorOfAnExit_NamesWhereItLeads(string destination)
        {
            // The kitchen window is the declared GatingItem of Behind House's way into the Kitchen, so
            // naming it as a destination ("go through the window", parsed as goto window) means that
            // exit - the same thing "enter window" already means via DoorReroute (issue #262).
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var matches = DestinationNavigation.ResolveAllAdjacent(destination, target.Context);

            matches.Should().ContainSingle();
            matches[0].Room.Should().BeOfType<Kitchen>();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ResolveAllAdjacent_TheHouse_FromBehindHouse_IsTheKitchen_NotWhichSideOfTheHouse(bool windowOpen)
        {
            // "house" is a word in "North of House" and "South of House", both neighbours of Behind House,
            // so it used to ask "Which do you mean, the North of House or the South of House?". But the
            // house you enter from here is the one behind the window: the original sends THROUGH the white
            // house to the Kitchen from EAST-OF-HOUSE (zork1/1actions.zil:117-123). An exit that names the
            // house outright beats two rooms that merely contain the word - including when the window is
            // shut, so the player hears it is closed rather than being walked around the house.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = windowOpen;

            var matches = DestinationNavigation.ResolveAllAdjacent("the white house", target.Context);

            matches.Should().ContainSingle();
            matches[0].Room.Should().BeOfType<Kitchen>();
            DestinationNavigation.ResolveAllAdjacent("house", target.Context).Should().ContainSingle()
                .Which.Room.Should().BeOfType<Kitchen>();
        }

        [Test]
        public void ResolveAllAdjacent_TheHouse_FromWestOfHouse_StillDoesNotPickARoom()
        {
            // The house alias belongs to Behind House's window exit only; elsewhere around the house
            // there is no way in, so "house" must not suddenly resolve to some neighbour.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<WestOfHouse>();

            // West of House has no exit to the Kitchen at all, so the leak this guards against would show
            // up as "house" picking out a single room, not as a Kitchen match.
            DestinationNavigation.ResolveAllAdjacent("house", target.Context)
                .Should().HaveCount(2)
                .And.OnlyContain(m => m.Room is NorthOfHouse || m.Room is SouthOfHouse);
        }

        [Test]
        public void ResolveAllAdjacent_TheForest_FromTheClearing_IsStillTheForestPath()
        {
            // The Clearing's neighbours are two rooms both named "Forest" (exact matches, but
            // indistinguishable, so dropped) and Forest Path. Preferring the exact matches must not throw
            // Forest Path away and then drop the Forests too, leaving nothing.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<Clearing>();

            DestinationNavigation.ResolveAllAdjacent("forest", target.Context).Should().ContainSingle()
                .Which.Room.Should().BeOfType<ForestPath>();
        }

        [Test]
        public void ResolveAllAdjacent_ReturnsNothing_ForANonAdjacentRoom()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();

            var matches = DestinationNavigation.ResolveAllAdjacent("reactor", target.Context);

            matches.Should().BeEmpty();
        }

        [Test]
        public void ResolveAllAdjacent_OnTheReservoir_DoesNotForkOnLake()
        {
            // Issue #268 review: "lake" was a synonym on all three reservoir rooms, so standing on the
            // central Reservoir (which forks N->Reservoir North and S->Reservoir South, both aliased
            // "lake") it asked "which one?". "lake" now lives only on the central Reservoir — the actual
            // lake bed — so there is nothing left to disambiguate from the bed itself.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<Reservoir>();

            DestinationNavigation.ResolveAllAdjacent("lake", target.Context).Should().BeEmpty();
        }

        [Test]
        public void ResolveAllAdjacent_FromAReservoirShore_StillReachesTheLakeBed()
        {
            // Guard the useful direction: from a shore the only "lake" neighbour is the central
            // Reservoir, so "go to the lake" still resolves to a single hop there.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<ReservoirNorth>();

            var matches = DestinationNavigation.ResolveAllAdjacent("lake", target.Context);

            matches.Should().ContainSingle();
            matches[0].Room.Should().BeOfType<Reservoir>();
        }

        [Test]
        public void ResolveAllAdjacent_InTheMaze_RefusesToNavigateByName()
        {
            // Regression guard on real maze rooms (the synthetic FakeRoom case lives in UnitTests):
            // every maze room neighbours 2+ rooms all named "Maze", so the name-uniqueness filter drops
            // them all — the maze stays a place you grope through, not one you can name your way across.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<MazeFour>();

            DestinationNavigation.ResolveAllAdjacent("maze", target.Context).Should().BeEmpty();
        }
    }

    /// <summary>
    /// A door declared as an exit's GatingItem also names where that exit leads ("go to the trap door",
    /// parsed as goto), the same as "enter trap door" via DoorReroute (#262). Pinned on Zork's other
    /// gated exits, including one the player hasn't discovered yet.
    /// </summary>
    [TestFixture]
    public class DoorsAsDestinations : EngineTestsBase
    {
        [Test]
        public async Task GoToTheTrapDoor_BeforeTheRugIsMoved_DoesNotGiveAwayTheTrapDoor()
        {
            // The trap door's exit is on the Living Room's map from the start, so "trap door" resolves
            // to it - but the exit's own failure message for an undiscovered door is the plain refusal,
            // which must stay free of any hint that a trap door exists.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<LivingRoom>();

            var response = await target.GetResponse("go to the trap door");

            target.Context.CurrentLocation.Should().BeOfType<LivingRoom>();
            response.Should().NotContainEquivalentOf("trap door");
        }

        [Test]
        public async Task GoToTheTrapDoor_OnceItIsOpen_GoesDownToTheCellar()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<LivingRoom>();
            await target.GetResponse("move rug");
            await target.GetResponse("open trap door");

            await target.GetResponse("go to the trap door");

            target.Context.CurrentLocation.Should().BeOfType<Cellar>();
        }

        [Test]
        public async Task GoToTheTrapDoor_FromTheCellar_WhenClosed_SaysSo()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<Cellar>();
            Repository.GetItem<TrapDoor>().IsOpen = false;

            var response = await target.GetResponse("go to the trap door");

            target.Context.CurrentLocation.Should().BeOfType<Cellar>();
            response.Should().Contain("The trap door is closed.");
        }

        [Test]
        public void TheGrating_NamesTheWayUpToTheClearing()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<GratingRoom>();

            DestinationNavigation.ResolveAllAdjacent("grate", target.Context)
                .Should().ContainSingle().Which.Room.Should().BeOfType<Clearing>();
        }

        [Test]
        public async Task GoToTheGrating_WhenClosed_SaysSo_AndStaysPut()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<GratingRoom>();

            var response = await target.GetResponse("go to the grating");

            target.Context.CurrentLocation.Should().BeOfType<GratingRoom>();
            response.Should().Contain("The grating is closed.");
        }

        [Test]
        public void TheWindow_FromInsideTheKitchen_NamesTheWayOut()
        {
            // The window gates the Kitchen's exit too, so from inside it names Behind House.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            DestinationNavigation.ResolveAllAdjacent("window", target.Context)
                .Should().ContainSingle().Which.Room.Should().BeOfType<BehindHouse>();
        }
    }

    [TestFixture]
    public class GoToNamedRoom : EngineTestsBase
    {
        [Test]
        public async Task GoToTheKitchen_WalksThere_WhenWindowOpen()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse("go to the kitchen");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task GoToTheKitchen_Blocked_WhenWindowClosed_GivesTheGatedMessage_AndStaysPut()
        {
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = false;

            var response = await target.GetResponse("go to the kitchen");

            response.Should().Contain("The kitchen window is closed.");
            target.Context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }

        [Test]
        public async Task EnterTheKitchen_WalksThere_WhenWindowOpen()
        {
            // Issue #268 flagship example: "enter the kitchen" (a room name, not an item in scope)
            // routes through the EnterSubLocationEngine fallback into destination navigation.
            var target = GetTarget();
            target.Context.CurrentLocation = Repository.GetLocation<BehindHouse>();
            Repository.GetItem<KitchenWindow>().IsOpen = true;

            await target.GetResponse("enter the kitchen");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [TestCase("go parlor")]
        [TestCase("walk to the parlor")]
        [TestCase("head lounge")]
        [TestCase("go living room")]
        public async Task TravelVerbStraightOntoARoomName_WithTheProductionDeterministicParser_WalksThere(
            string input)
        {
            // PR #449 review: room aliases ("parlor", "lounge") joined the noun vocabulary, so the
            // deterministic parser read "go parlor" as verb + object and nothing moved the player. A
            // travel verb followed by a room name is destination navigation, with or without the "to".
            var target = GetTarget(new DeterministicFirstTestParser(new ZorkOneGlobalCommandFactory()));
            target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();

            await target.GetResponse(input);

            target.Context.CurrentLocation.Should().BeOfType<LivingRoom>();
        }
    }

    [TestFixture]
    public class WhenTheRoomCannotBeReached : EngineTestsBase
    {
        [Test]
        public async Task TheEngineRefuses_AndDoesNotMove()
        {
            // Direct engine test with generation disabled so the refusal is the deterministic canned
            // line rather than an AI narration.
            Repository.Reset();
            var context = new ZorkIContext { CurrentLocation = Repository.GetLocation<BehindHouse>() };
            var disabledClient = new Mock<IGenerationClient>();
            disabledClient.Setup(c => c.IsDisabled).Returns(true);

            var engine = new DestinationNavigationEngine();
            var result = await engine.Process(
                new GoToDestinationIntent { Destination = "reactor" }, context, disabledClient.Object);

            result.ResultMessage.Should().Be("You can't get there from here. ");
            context.CurrentLocation.Should().BeOfType<BehindHouse>();
        }
    }

    /// <summary>
    ///     gpt-5.4 (the parser model after gpt-4o retired) tags "go into the house" as a goto for the
    ///     house AND adds the direction the player meant. No room is called "house", so the goto alone
    ///     asked "North of House or South of House?" (and "window" was refused), where gpt-4o's plain
    ///     move went in through the window. These responses are gpt-5.4's verbatim output from the live
    ///     parser battery.
    /// </summary>
    [TestFixture]
    public class WhenTheModelAlsoTagsADirection : EngineTestsBase
    {
        [TestCase("go into the house", "<intent>goto</intent>\n<verb>go</verb>\n<noun>house</noun>\n<direction>in</direction>")]
        [TestCase("enter the house", "<intent>goto</intent>\n<verb>enter</verb>\n<noun>house</noun>\n<direction>enter</direction>")]
        [TestCase("go through the window", "<intent>goto</intent>\n<verb>go</verb>\n<noun>window</noun>\n<direction>enter</direction>")]
        public async Task ADestinationThatPicksOutNoSingleRoom_FallsBackToTheDirection(string input, string response)
        {
            var (context, client) = BehindHouseWithTheWindowOpen();

            var intent = ParsingHelper.GetIntent(input, response, null);
            await new DestinationNavigationEngine().Process(intent, context, client);

            context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task AMatchedDestination_WinsOverTheDirection()
        {
            // The named room is the player's real intent; a stray direction tag must not redirect it.
            var (context, client) = BehindHouseWithTheWindowOpen();

            var intent = ParsingHelper.GetIntent("go to the kitchen",
                "<intent>goto</intent>\n<noun>kitchen</noun>\n<direction>north</direction>", null);
            await new DestinationNavigationEngine().Process(intent, context, client);

            context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        private static (ZorkIContext, IGenerationClient) BehindHouseWithTheWindowOpen()
        {
            Repository.Reset();
            var context = new ZorkIContext { CurrentLocation = Repository.GetLocation<BehindHouse>() };
            Repository.GetItem<KitchenWindow>().IsOpen = true;
            var disabledClient = new Mock<IGenerationClient>();
            disabledClient.Setup(c => c.IsDisabled).Returns(true);
            return (context, disabledClient.Object);
        }
    }
}
