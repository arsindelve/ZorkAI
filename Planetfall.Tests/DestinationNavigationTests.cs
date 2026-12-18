using FluentAssertions;
using GameEngine;
using GameEngine.IntentEngine;
using Model.AIGeneration;
using Model.Intent;
using Moq;
using NUnit.Framework;
using Planetfall.Item.Kalamontee.Admin;
using Planetfall.Location.Feinstein;
using Planetfall.Location.Kalamontee;
using Planetfall.Location.Kalamontee.Mech;
using Planetfall.Location.Shuttle;

namespace Planetfall.Tests;

/// <summary>
/// Issue #268 — destination navigation must ASK when a name matches more than one adjacent room.
/// In the Elevator Lobby, "enter elevator" matches both the Upper and Lower elevators, so the engine
/// reuses its existing disambiguation flow ("which one?") rather than silently picking one.
/// </summary>
public class DestinationNavigationTests : EngineTestsBase
{
    [TestFixture]
    public class TheResolver : EngineTestsBase
    {
        [Test]
        public void ResolveAllAdjacent_InTheLobby_MatchesBothElevators()
        {
            var target = GetTarget();
            StartHere<ElevatorLobby>();

            var matches = DestinationNavigation.ResolveAllAdjacent("elevator", target.Context);

            matches.Should().HaveCount(2);
            matches.Select(m => m.Room.GetType())
                .Should().BeEquivalentTo([typeof(UpperElevator), typeof(LowerElevator)]);
        }

        [Test]
        public void BuildDisambiguation_NamesBothElevators()
        {
            var target = GetTarget();
            StartHere<ElevatorLobby>();
            var matches = DestinationNavigation.ResolveAllAdjacent("elevator", target.Context);

            var disambiguation = DestinationNavigation.BuildDisambiguation(matches);

            disambiguation.InteractionMessage.Should().Contain("Which do you mean");
            disambiguation.InteractionMessage.Should().Contain("Upper Elevator");
            disambiguation.InteractionMessage.Should().Contain("Lower Elevator");
        }

        [Test]
        public void ResolveAllAdjacent_WorkshopFromMechCorridorSouth_ResolvesToTheMachineShopOnly()
        {
            // Issue #268 review: "workshop" had been added to all three Mech shops, so from the corridor
            // that exits to all three it produced a dead 3-way "which one?" that could never move. The
            // alias now names only the Machine Shop (the actual workshop), resolving to a single hop.
            var target = GetTarget();
            StartHere<MechCorridorSouth>();

            var matches = DestinationNavigation.ResolveAllAdjacent("workshop", target.Context);

            matches.Should().ContainSingle();
            matches[0].Room.Should().BeOfType<MachineShop>();
        }

        [Test]
        public void ResolveAllAdjacent_WithADistinguishingName_PicksOne()
        {
            // "blue" only belongs to the Upper Elevator, so it resolves to a single room — the property
            // the disambiguation follow-up relies on.
            var target = GetTarget();
            StartHere<ElevatorLobby>();

            var matches = DestinationNavigation.ResolveAllAdjacent("blue", target.Context);

            matches.Should().ContainSingle();
            matches[0].Room.Should().BeOfType<UpperElevator>();
        }
    }

    [TestFixture]
    public class EnterElevator : EngineTestsBase
    {
        [Test]
        public async Task AsksWhichOne_AndDoesNotMove()
        {
            var target = GetTarget();
            StartHere<ElevatorLobby>();

            var response = await target.GetResponse("enter elevator");

            response.Should().Contain("Which do you mean");
            response.Should().Contain("Upper Elevator");
            response.Should().Contain("Lower Elevator");
            target.Context.CurrentLocation.Should().BeOfType<ElevatorLobby>();
        }

        [Test]
        public async Task ThenAnswerBlue_WithDoorClosed_ReportsClosedDoor_AndStaysPut()
        {
            // End-to-end: the "which one?" answer flows through the existing DisambiguationProcessor,
            // re-issues "go to the upper elevator", resolves to the single (gated) exit, and MoveEngine
            // surfaces the closed-door message — no teleport.
            var target = GetTarget();
            StartHere<ElevatorLobby>();

            await target.GetResponse("enter elevator");
            var response = await target.GetResponse("blue");

            response.Should().Contain("The door is closed.");
            target.Context.CurrentLocation.Should().BeOfType<ElevatorLobby>();
        }

        [Test]
        public async Task ThenAnswerBlue_WithBothDoorsOpen_EntersTheUpperElevator()
        {
            // Both doors open => both elevators are passable, so "enter elevator" still asks which one;
            // answering "blue" then walks into the upper car. (With only one door open the resolver now
            // prefers the single reachable car and skips the question — see PrefersThePresentNeighbour.)
            var target = GetTarget();
            StartHere<ElevatorLobby>();
            GetItem<UpperElevatorDoor>().IsOpen = true;
            GetItem<LowerElevatorDoor>().IsOpen = true;
            GetLocation<UpperElevator>().InLobby = true;

            await target.GetResponse("enter elevator");
            await target.GetResponse("blue");

            target.Context.CurrentLocation.Should().BeOfType<UpperElevator>();
        }

        [Test]
        public async Task PrefersThePresentNeighbour_WhenOnlyOneElevatorIsOpen()
        {
            // Only the upper door is open => only the upper car is currently reachable, so "enter
            // elevator" should go straight there without asking which one.
            var target = GetTarget();
            StartHere<ElevatorLobby>();
            GetItem<UpperElevatorDoor>().IsOpen = true;
            GetLocation<UpperElevator>().InLobby = true;

            var response = await target.GetResponse("enter elevator");

            response.Should().NotContain("Which do you mean");
            target.Context.CurrentLocation.Should().BeOfType<UpperElevator>();
        }
    }

    /// <summary>
    /// A door declared as an exit's GatingItem also names where that exit leads, so "go to the door" /
    /// "go through the red door" (parsed as goto) behave like "enter door" does via DoorReroute (#262).
    /// These pin that rule on real rooms, including the Elevator Lobby, where two exits share "door".
    /// </summary>
    [TestFixture]
    public class DoorsAsDestinations : EngineTestsBase
    {
        [Test]
        public void InTheLobby_TheSharedWordDoor_MatchesBothElevators()
        {
            var target = GetTarget();
            StartHere<ElevatorLobby>();

            DestinationNavigation.ResolveAllAdjacent("door", target.Context)
                .Select(m => m.Room.GetType())
                .Should().BeEquivalentTo([typeof(UpperElevator), typeof(LowerElevator)]);
        }

        [TestCase("blue door", typeof(UpperElevator))]
        [TestCase("upper elevator door", typeof(UpperElevator))]
        [TestCase("red door", typeof(LowerElevator))]
        [TestCase("lower elevator door", typeof(LowerElevator))]
        public void InTheLobby_ADoorsOwnName_PicksItsElevator(string destination, Type expected)
        {
            var target = GetTarget();
            StartHere<ElevatorLobby>();

            DestinationNavigation.ResolveAllAdjacent(destination, target.Context)
                .Should().ContainSingle().Which.Room.Should().BeOfType(expected);
        }

        [Test]
        public async Task GoToTheDoor_InTheLobby_AsksWhichOne_AndDoesNotMove()
        {
            var target = GetTarget();
            StartHere<ElevatorLobby>();
            // Both doors shut, so neither car is preferred for being reachable: "door" names both exits
            // equally. (With only one car reachable the resolver goes straight there instead - see
            // PrefersThePresentNeighbour_WhenOnlyOneElevatorIsOpen.)

            var response = await target.GetResponse("go to the door");

            response.Should().Contain("Which do you mean");
            response.Should().Contain("Upper Elevator");
            response.Should().Contain("Lower Elevator");
            target.Context.CurrentLocation.Should().BeOfType<ElevatorLobby>();
        }

        [Test]
        public async Task GoToTheRedDoor_WhenItIsClosed_SaysSo_AndDoesNotMove()
        {
            var target = GetTarget();
            StartHere<ElevatorLobby>();

            var response = await target.GetResponse("go to the red door");

            response.Should().Contain("The door is closed.");
            target.Context.CurrentLocation.Should().BeOfType<ElevatorLobby>();
        }

        [Test]
        public async Task GoToTheKitchenDoor_FromTheMessHall_WalksIntoTheKitchen_WhenOpen()
        {
            var target = GetTarget();
            StartHere<MessHall>();
            GetItem<KitchenDoor>().IsOpen = true;

            await target.GetResponse("go to the kitchen door");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task GoToTheDoor_FromTheMessHall_WhenClosed_GivesTheDoorsMessage()
        {
            var target = GetTarget();
            StartHere<MessHall>();
            GetItem<KitchenDoor>().IsOpen = false;

            var response = await target.GetResponse("go to the door");

            response.Should().Contain("The door is closed.");
            target.Context.CurrentLocation.Should().BeOfType<MessHall>();
        }

        [Test]
        public void OnlyTheGatedExit_AnswersToDoor()
        {
            // Mess Corridor has four exits but only the north one, to Storage West, is gated by a door
            // (the padlocked mess door): "door" must name that exit and none of the open ones.
            var target = GetTarget();
            StartHere<MessCorridor>();

            DestinationNavigation.ResolveAllAdjacent("door", target.Context)
                .Should().ContainSingle().Which.Room.Should().BeOfType<StorageWest>();
        }
    }

    /// <summary>
    /// The headline acceptance: a player can name a room by a natural short form that is a word of its
    /// title — "enter the mess", "go to the kitchen", "walk into the shuttle" — and travel there. These
    /// resolve deterministically via word-matching; colloquial aliases not in the title (galley, train)
    /// are resolved by the AI parser using the reachable-rooms list it is now given.
    /// </summary>
    [TestFixture]
    public class NaturalRoomNames : EngineTestsBase
    {
        [Test]
        public async Task EnterTheMess_FromTheCorridor_WalksToTheMessHall()
        {
            var target = GetTarget();
            StartHere<MessCorridor>();

            await target.GetResponse("enter the mess");

            target.Context.CurrentLocation.Should().BeOfType<MessHall>();
        }

        [Test]
        public async Task GoToTheKitchen_FromTheMessHall_WalksThere_WhenDoorOpen()
        {
            var target = GetTarget();
            StartHere<MessHall>();
            GetItem<KitchenDoor>().IsOpen = true;

            await target.GetResponse("go to the kitchen");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task GoToTheGalley_AfterAiNormalizesItToKitchen_WalksToTheKitchen()
        {
            // Documents the CONTRACT, not the AI: the live AI normalizes a non-title colloquialism
            // ("galley" -> "kitchen") in the prompt (untestable deterministically); the base-mapping
            // stubs that step, so this asserts only the engine's half — that the normalized destination
            // then word-matches and walks to the Kitchen.
            var target = GetTarget();
            StartHere<MessHall>();
            GetItem<KitchenDoor>().IsOpen = true;

            await target.GetResponse("go to the galley");

            target.Context.CurrentLocation.Should().BeOfType<Kitchen>();
        }

        [Test]
        public async Task GoToTheKitchen_Blocked_WhenDoorClosed_GivesTheGatedMessage_AndStaysPut()
        {
            var target = GetTarget();
            StartHere<MessHall>();
            GetItem<KitchenDoor>().IsOpen = false;

            var response = await target.GetResponse("go to the kitchen");

            response.Should().Contain("The door is closed.");
            target.Context.CurrentLocation.Should().BeOfType<MessHall>();
        }

        [Test]
        public async Task WalkIntoTheShuttle_WhenOnlyOneCarIsPresent_EntersThatCar()
        {
            var target = GetTarget();
            StartHere<KalamonteePlatform>();
            // Betty's car at the platform, Alfie's sent down the tunnel: "the shuttle" should mean the
            // one that's actually here, not ask.
            GetLocation<BettyControlEast>().TunnelPosition = 0;
            GetLocation<AlfieControlEast>().TunnelPosition = 190;

            var response = await target.GetResponse("walk into the shuttle");

            response.Should().NotContain("Which do you mean");
            target.Context.CurrentLocation.Should().BeOfType<ShuttleCarBetty>();
        }

        [Test]
        public async Task EnterTheTrain_ResolvesViaTheNonTitleSynonym()
        {
            // "train"/"transport" aren't in the title "Shuttle Car Alfie" — they're curated synonyms on
            // ShuttleCabin. Default: only Alfie is at the Kalamontee platform.
            var target = GetTarget();
            StartHere<KalamonteePlatform>();
            GetLocation<AlfieControlEast>().TunnelPosition = 0;
            GetLocation<BettyControlEast>().TunnelPosition = 24;

            await target.GetResponse("enter the train");

            target.Context.CurrentLocation.Should().BeOfType<ShuttleCarAlfie>();
        }

        [Test]
        public async Task GoToAlfie_ByName_EntersAlfiesCar()
        {
            var target = GetTarget();
            StartHere<KalamonteePlatform>();
            GetLocation<AlfieControlEast>().TunnelPosition = 0;
            GetLocation<BettyControlEast>().TunnelPosition = 24;

            await target.GetResponse("go to alfie");

            target.Context.CurrentLocation.Should().BeOfType<ShuttleCarAlfie>();
        }

        [Test]
        public async Task EnterTheShuttle_WhenBothCarsPresent_AsksWhichOne()
        {
            var target = GetTarget();
            StartHere<KalamonteePlatform>();
            // Bring both cars to the platform, so "the shuttle" is genuinely ambiguous.
            GetLocation<BettyControlEast>().TunnelPosition = 0;
            GetLocation<AlfieControlEast>().TunnelPosition = 0;

            var response = await target.GetResponse("enter the shuttle");

            response.Should().Contain("Which do you mean");
            response.Should().Contain("Shuttle Car Betty");
            response.Should().Contain("Shuttle Car Alfie");
            target.Context.CurrentLocation.Should().BeOfType<KalamonteePlatform>();
        }

        [Test]
        public async Task EnterTheShuttle_ThenAnswerBetty_EntersBettysCar()
        {
            var target = GetTarget();
            StartHere<KalamonteePlatform>();
            GetLocation<BettyControlEast>().TunnelPosition = 0;
            GetLocation<AlfieControlEast>().TunnelPosition = 0;

            await target.GetResponse("enter the shuttle");
            await target.GetResponse("betty");

            target.Context.CurrentLocation.Should().BeOfType<ShuttleCarBetty>();
        }
    }

    /// <summary>
    /// Reproduction for the playtest report: standing in the Reactor Lobby (whose west exit leads to
    /// Deck Nine), "go to deck nine" was refused with "you can't get there from here" even though Deck
    /// Nine is a direct exit. (Issue #268 follow-up.)
    /// </summary>
    [TestFixture]
    public class GoToAnAdjacentRoomOnTheFeinstein : EngineTestsBase
    {
        [Test]
        public void ResolveAllAdjacent_FromReactorLobby_FindsDeckNine_SpelledOut()
        {
            var target = GetTarget();
            StartHere<ReactorLobby>();

            var matches = DestinationNavigation.ResolveAllAdjacent("deck nine", target.Context);

            matches.Should().ContainSingle();
            matches[0].Room.Should().BeOfType<DeckNine>();
        }

        [Test]
        public void ResolveAllAdjacent_FromReactorLobby_FindsDeckNine_WrittenWithADigit()
        {
            // The playtest bug: the AI parser rendered "deck nine" as "deck 9" (its usual habit for
            // spelled-out numbers), which the room titled "Deck Nine" did not match — so an adjacent
            // room was refused with "you can't get there from here". Fixed by giving Deck Nine an
            // explicit "deck 9" alias (DeckNine.cs).
            var target = GetTarget();
            StartHere<ReactorLobby>();

            var matches = DestinationNavigation.ResolveAllAdjacent("deck 9", target.Context);

            matches.Should().ContainSingle();
            matches[0].Room.Should().BeOfType<DeckNine>();
        }

        [Test]
        public void ResolveAllAdjacent_FromGangway_TellsTheTwoDecksApartByDigit()
        {
            // The Gangway connects Deck Eight (up) and Deck Nine (down), so it is adjacent to both. The
            // explicit "deck 8"/"deck 9" aliases must each resolve to their OWN deck — a digit alias on
            // one must not bleed onto the other.
            var target = GetTarget();
            StartHere<Gangway>();

            var nine = DestinationNavigation.ResolveAllAdjacent("deck 9", target.Context);
            nine.Should().ContainSingle();
            nine[0].Room.Should().BeOfType<DeckNine>();

            var eight = DestinationNavigation.ResolveAllAdjacent("deck 8", target.Context);
            eight.Should().ContainSingle();
            eight[0].Room.Should().BeOfType<DeckEight>();
        }

        [Test]
        public async Task GoToDeck9_FromReactorLobby_WalksThere()
        {
            var target = GetTarget();
            StartHere<ReactorLobby>();
            var disabledClient = new Mock<IGenerationClient>();
            disabledClient.Setup(c => c.IsDisabled).Returns(true);

            var engine = new DestinationNavigationEngine();
            var result = await engine.Process(
                new GoToDestinationIntent { Destination = "deck 9" }, target.Context, disabledClient.Object);

            result.ResultMessage.Should().NotContain("can't get there");
            target.Context.CurrentLocation.Should().BeOfType<DeckNine>();
        }
    }
}
