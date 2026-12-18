using GameEngine.IntentEngine;
using GameEngine.Location;
using Model.Interface;
using Model.Location;
using Model.Movement;

namespace UnitTests.IntentEngine;

/// <summary>
/// Focused unit tests for the issue #268 destination-navigation disambiguation builder. Uses a minimal
/// real <see cref="LocationBase"/> so we can control names/synonyms without standing up a game world.
/// (Full resolver + engine behaviour is covered against real rooms in ZorkOne.Tests / Planetfall.Tests.)
/// </summary>
[TestFixture]
public class DestinationNavigationTests
{
    private sealed class FakeRoom(string name, string[] nouns) : LocationBase
    {
        public override string Name => name;
        public override string[] NounsForMatching => nouns;
        public override void Init() { }
        protected override Dictionary<Direction, MovementParameters> Map(IContext context) => new();
        protected override string GetContextBasedDescription(IContext context) => string.Empty;
    }

    // A room whose exits we control, so we can place specific neighbours around it for resolver tests.
    private sealed class HubRoom(Dictionary<Direction, MovementParameters> exits) : LocationBase
    {
        public override string Name => "Hub";
        public override void Init() { }
        protected override Dictionary<Direction, MovementParameters> Map(IContext context) => exits;
        protected override string GetContextBasedDescription(IContext context) => string.Empty;
    }

    [Test]
    public void BuildDisambiguation_TreatsIntraRoomDuplicateSynonymAsDistinguishing_NotShared()
    {
        // Regression for the share/dedupe trap: a synonym a SINGLE room lists twice ("dome" and "the
        // dome" both normalize to "dome") must not be mistaken for a noun SHARED across the matched
        // rooms and stripped from that room's reply keys. Only a noun owned by 2+ distinct rooms is
        // "shared". Before the fix, "dome" was counted twice from one room, marked shared, and dropped.
        var dome = new FakeRoom("Dome Room", ["dome room", "dome", "the dome"]);
        var control = new FakeRoom("Control Room", ["control room", "control"]);

        var matches = new List<(Direction, ILocation)> { (Direction.N, dome), (Direction.S, control) };

        var result = DestinationNavigation.BuildDisambiguation(matches);

        // "dome" belongs only to the Dome Room, so it must remain a usable reply key that resolves there.
        result.PossibleResponses.Should().ContainKey("dome");
        result.PossibleResponses["dome"].Should().Be("dome room");
    }

    [Test]
    public void BuildDisambiguation_ExcludesTrulySharedSynonym_FromReplyKeys()
    {
        // Guard the other side: a term genuinely owned by BOTH rooms ("elevator") must NOT be a reply
        // key — answering it would be ambiguous all over again — while the distinguishing words remain.
        var upper = new FakeRoom("Upper Elevator", ["upper elevator", "elevator", "upper"]);
        var lower = new FakeRoom("Lower Elevator", ["lower elevator", "elevator", "lower"]);

        var matches = new List<(Direction, ILocation)> { (Direction.N, upper), (Direction.S, lower) };

        var result = DestinationNavigation.BuildDisambiguation(matches);

        result.PossibleResponses.Should().NotContainKey("elevator");
        result.PossibleResponses.Should().ContainKey("upper");
        result.PossibleResponses.Should().ContainKey("lower");
    }

    [Test]
    public void BuildDisambiguation_DoesNotEmitSingleCharacterReplyKeys()
    {
        // Rooms whose titles differ by a single character ("Dorm C" vs "Dorm D") would otherwise yield
        // one-letter reply keys "c"/"d". The DisambiguationProcessor matches replies by SUBSTRING, so
        // "the second one" (contains 'c') would silently route to Dorm C. Single-character keys are too
        // collision-prone to be safe; only the full names remain as keys.
        var dormC = new FakeRoom("Dorm C", []);
        var dormD = new FakeRoom("Dorm D", []);

        var matches = new List<(Direction, ILocation)> { (Direction.S, dormC), (Direction.N, dormD) };

        var result = DestinationNavigation.BuildDisambiguation(matches);

        result.PossibleResponses.Should().NotContainKey("c");
        result.PossibleResponses.Should().NotContainKey("d");
        // The unambiguous full names are still usable answers.
        result.PossibleResponses.Should().ContainKey("dorm c");
        result.PossibleResponses.Should().ContainKey("dorm d");
    }

    [Test]
    public void ResolveAllAdjacent_RefusesIndistinguishableRepeatedRooms()
    {
        // The maze/forest/coal-mine trap: when 2+ ADJACENT rooms share the SAME name (the 15 identical
        // "Maze" rooms, the four "Forest" rooms, the two "Cave"s), the player cannot pick one by name
        // and a "the Maze or the Maze?" prompt is nonsense that loops. Such repeated rooms must not be
        // navigable by name at all — resolution returns nothing.
        var mazeA = new FakeRoom("Maze", []);
        var mazeB = new FakeRoom("Maze", []);
        var here = new HubRoom(new Dictionary<Direction, MovementParameters>
        {
            { Direction.N, new MovementParameters { Location = mazeA } },
            { Direction.S, new MovementParameters { Location = mazeB } }
        });
        var context = Mock.Of<IContext>(c => c.CurrentLocation == here);

        DestinationNavigation.ResolveAllAdjacent("maze", context).Should().BeEmpty();
    }

    [Test]
    public void ResolveAllAdjacent_KeepsDistinctlyNamedAdjacentRooms()
    {
        // Guard against over-reach: rooms with DISTINCT names (Upper/Lower Elevator, Dorm C/Dorm D)
        // are genuinely distinguishable and must still disambiguate normally.
        var upper = new FakeRoom("Upper Elevator", []);
        var lower = new FakeRoom("Lower Elevator", []);
        var here = new HubRoom(new Dictionary<Direction, MovementParameters>
        {
            { Direction.N, new MovementParameters { Location = upper } },
            { Direction.S, new MovementParameters { Location = lower } }
        });
        var context = Mock.Of<IContext>(c => c.CurrentLocation == here);

        DestinationNavigation.ResolveAllAdjacent("elevator", context).Should().HaveCount(2);
    }

    // A door to declare as an exit's GatingItem.
    private sealed class FakeDoor(params string[] nouns) : GameEngine.Item.ItemBase
    {
        public override string[] NounsForMatching => nouns;
    }

    private static IContext StandingIn(Dictionary<Direction, MovementParameters> exits) =>
        Mock.Of<IContext>(c => c.CurrentLocation == new HubRoom(exits));

    [TestFixture]
    public class ExactNamesOutrankWordsInLongerNames
    {
        [Test]
        public void ARoomNamedExactly_BeatsARoomWhoseNameMerelyContainsTheWord()
        {
            // "office" IS the Office and is only a word in "Brig Office": that's one room, not "which one?".
            var office = new FakeRoom("Office", []);
            var brigOffice = new FakeRoom("Brig Office", []);
            var context = StandingIn(new()
            {
                { Direction.N, new MovementParameters { Location = office } },
                { Direction.S, new MovementParameters { Location = brigOffice } }
            });

            var matches = DestinationNavigation.ResolveAllAdjacent("the office", context);

            matches.Should().ContainSingle().Which.Room.Should().BeSameAs(office);
        }

        [Test]
        public void AnExactSynonym_CountsAsExact()
        {
            var galley = new FakeRoom("Galley", ["kitchen"]);
            var kitchenGarden = new FakeRoom("Kitchen Garden", []);
            var context = StandingIn(new()
            {
                { Direction.N, new MovementParameters { Location = galley } },
                { Direction.S, new MovementParameters { Location = kitchenGarden } }
            });

            DestinationNavigation.ResolveAllAdjacent("kitchen", context)
                .Should().ContainSingle().Which.Room.Should().BeSameAs(galley);
        }

        [Test]
        public void TwoRoomsThatOnlyContainTheWord_StillAsksWhichOne()
        {
            // With no exact match the ranking changes nothing: both partial matches survive.
            var brigOffice = new FakeRoom("Brig Office", []);
            var brigCell = new FakeRoom("Brig Cell", []);
            var context = StandingIn(new()
            {
                { Direction.N, new MovementParameters { Location = brigOffice } },
                { Direction.S, new MovementParameters { Location = brigCell } }
            });

            DestinationNavigation.ResolveAllAdjacent("brig", context).Should().HaveCount(2);
        }

        [Test]
        public void TwoExactMatches_StillAsksWhichOne()
        {
            var upper = new FakeRoom("Upper Lift", ["lift"]);
            var lower = new FakeRoom("Lower Lift", ["lift"]);
            var context = StandingIn(new()
            {
                { Direction.N, new MovementParameters { Location = upper } },
                { Direction.S, new MovementParameters { Location = lower } }
            });

            DestinationNavigation.ResolveAllAdjacent("lift", context).Should().HaveCount(2);
        }

        [Test]
        public void AnExactMatchBehindAClosedDoor_StillBeatsAnOpenPartialMatch()
        {
            // The ranking runs before the "prefer what's passable" step, so a shut door answers for
            // itself ("The door is closed.") instead of the player being walked somewhere they didn't name.
            var office = new FakeRoom("Office", []);
            var brigOffice = new FakeRoom("Brig Office", []);
            var context = StandingIn(new()
            {
                { Direction.N, new MovementParameters { Location = office, CanGo = _ => false } },
                { Direction.S, new MovementParameters { Location = brigOffice } }
            });

            DestinationNavigation.ResolveAllAdjacent("office", context)
                .Should().ContainSingle().Which.Room.Should().BeSameAs(office);
        }
    }

    [TestFixture]
    public class ExitAliasesAndDoors
    {
        [Test]
        public void TheExitsGatingItem_NamesWhereItLeads()
        {
            var cellar = new FakeRoom("Cellar", []);
            var context = StandingIn(new()
            {
                { Direction.Down, new MovementParameters { Location = cellar, GatingItem = new FakeDoor("trap door", "door") } },
                { Direction.N, new MovementParameters { Location = new FakeRoom("Hallway", []) } }
            });

            DestinationNavigation.ResolveAllAdjacent("trap door", context)
                .Should().ContainSingle().Which.Room.Should().BeSameAs(cellar);
            DestinationNavigation.ResolveAllAdjacent("door", context)
                .Should().ContainSingle().Which.Room.Should().BeSameAs(cellar);
        }

        [Test]
        public void ADestinationAlias_NamesThatExitsRoom()
        {
            var kitchen = new FakeRoom("Kitchen", []);
            var context = StandingIn(new()
            {
                { Direction.W, new MovementParameters { Location = kitchen, DestinationAliases = ["house"] } },
                { Direction.N, new MovementParameters { Location = new FakeRoom("North of House", []) } },
                { Direction.S, new MovementParameters { Location = new FakeRoom("South of House", []) } }
            });

            DestinationNavigation.ResolveAllAdjacent("house", context)
                .Should().ContainSingle().Which.Room.Should().BeSameAs(kitchen);
        }

        [Test]
        public void AnAlias_IsOnlyOnTheExitThatDeclaresIt_NotOnTheRoom()
        {
            // The same Kitchen reached by an exit WITHOUT the alias is not called "house".
            var kitchen = new FakeRoom("Kitchen", []);
            var context = StandingIn(new()
            {
                { Direction.E, new MovementParameters { Location = kitchen } }
            });

            DestinationNavigation.ResolveAllAdjacent("house", context).Should().BeEmpty();
        }

        [Test]
        public void TheSameDoorNounOnTwoExits_AsksWhichRoom()
        {
            var upper = new FakeRoom("Upper Lift", []);
            var lower = new FakeRoom("Lower Lift", []);
            var context = StandingIn(new()
            {
                { Direction.N, new MovementParameters { Location = upper, GatingItem = new FakeDoor("blue door", "door") } },
                { Direction.S, new MovementParameters { Location = lower, GatingItem = new FakeDoor("red door", "door") } }
            });

            DestinationNavigation.ResolveAllAdjacent("door", context).Should().HaveCount(2);
            DestinationNavigation.ResolveAllAdjacent("red door", context)
                .Should().ContainSingle().Which.Room.Should().BeSameAs(lower);
        }

        [Test]
        public void AnUngatedExit_GetsNothingFromSomeoneElsesDoor()
        {
            var cellar = new FakeRoom("Cellar", []);
            var context = StandingIn(new()
            {
                { Direction.Down, new MovementParameters { Location = cellar } }
            });

            DestinationNavigation.ResolveAllAdjacent("door", context).Should().BeEmpty();
        }
    }
}
