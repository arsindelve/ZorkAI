using GameEngine;
using GameEngine.IntentEngine;
using Model.Intent;
using Model.Interface;
using Model.Item;
using Model.Location;
using Model.Movement;

namespace IntegrationTests.Outcomes;

/// <summary>
///     Every door in the games, by where the player ends up. The cases come from the maps: each exit a room
///     declares a door for (<see cref="MovementParameters.GatingItem" />), open and shut, said every way a player
///     would say it. The map is also the answer: the player must end up where walking that direction puts them,
///     and a shut door must say what it says to the direction. A new door is covered without anyone adding it.
///     <para>
///     When a case fails, the live parser has answered in a shape the engine does not act on. Pin that shape in a
///     unit test beside the room's own (as <c>KitchenWindowTests</c> does) and fix the cause there.
///     </para>
/// </summary>
[TestFixture]
[Explicit("Calls the live OpenAI command parser and Jev")]
[Category("LiveOutcomes")]
[NonParallelizable]
public class DoorsLiveTests
{
    [TearDown]
    public void TearDown() => Repository.Reset();

    // What the game itself calls the door when it asks which one is meant: "trap door", not "door".
    private static string FullName(IItem gate) => gate.NounsForMatching.MaxBy(noun => noun.Length)!;

    public sealed record Door(Game Game, Type Room, Direction Direction, Type Gate, string GateName, bool? Open)
    {
        public override string ToString() =>
            $"{Game} {Room.Name} {Direction} ({GateName}{(Open is null ? "" : Open.Value ? ", open" : ", shut")})";
    }

    private static readonly string[] ThroughTheDoor =
    [
        "go through the {0}", "walk through the {0}", "enter the {0}", "step through the {0}",
        "leave through the {0}", "exit through the {0}", "use the {0} to get out of here"
    ];

    private static readonly string[] ToThePlace =
    [
        "go to the {1}", "enter the {1}", "go into the {1}", "enter the {1} through the {0}",
        "go through the {0} to the {1}", "get into the {1} by the {0}"
    ];

    /// <summary>Every exit with a door, in each state the door can be put in.</summary>
    private static IEnumerable<(Door Door, string[] Places)> Doors()
    {
        foreach (var game in Enum.GetValues<Game>())
        {
            Repository.Reset();
            var context = LiveWorld.BareContext(game);
            var found = new List<(Door, string[])>();
            foreach (var type in LiveWorld.RoomTypes(game))
            {
                ILocation room;
                try
                {
                    room = LiveWorld.Room(type);
                    context.CurrentLocation = room;
                }
                catch (Exception)
                {
                    continue; // a room that cannot stand alone is not one a player is teleported into
                }

                foreach (var direction in Enum.GetValues<Direction>())
                {
                    if (room.Navigate(direction, context) is not { GatingItem: { } gate, Location: { } leadsTo } exit)
                        continue;

                    // Only the names that pick out this exit and no other from here.
                    var places = new[] { leadsTo.Name }.Concat(exit.DestinationAliases)
                        .Select(name => name.ToLowerInvariant())
                        .Where(name => DestinationNavigation.ResolveAllAdjacent(name, context) is [var only] &&
                                       only.Direction == direction)
                        .Distinct().ToArray();

                    bool?[] states = gate is IOpenAndClose ? [true, false] : [null];
                    found.AddRange(states.Select(open =>
                        (new Door(game, type, direction, gate.GetType(), FullName(gate), open), places)));
                }
            }

            foreach (var door in found)
                yield return door;
        }

        Repository.Reset();
    }

    public static IEnumerable<TestCaseData> Cases()
    {
        foreach (var (door, places) in Doors())
        {
            foreach (var phrasing in ThroughTheDoor)
                yield return Case(door, string.Format(phrasing, door.GateName));
            foreach (var place in places)
            foreach (var phrasing in ToThePlace)
                yield return Case(door, string.Format(phrasing, door.GateName, place));
        }

        static TestCaseData Case(Door door, string command) =>
            new TestCaseData(door, command).SetName($"{door}: {command}");
    }

    [TestCaseSource(nameof(Cases))]
    public async Task EndsUpWhereTheDirectionLeads(Door door, string command)
    {
        // What the map says: the same world, walked by direction, with no parser in it.
        var (_, byMap) = Stand(door);
        var from = byMap.CurrentLocation;
        var (_, said) = await new MoveEngine().Process(new MoveIntent { Direction = door.Direction }, byMap,
            LiveWorld.Narrator());
        var expected = byMap.CurrentLocation;

        var (engine, context) = Stand(door);
        var reply = await engine.GetResponse(command) ?? "";
        Console.WriteLine($"> {command}\n{reply.Trim()}\n\n(by direction: {said.Trim()})");

        context.CurrentLocation.GetType().Should().Be(expected.GetType(),
            $"that is where going {door.Direction} from {door.Room.Name} leads");
        if (ReferenceEquals(expected, from))
            reply.Should().Contain(FirstSentence(said), "the way is shut, and says so");
    }

    private static (IGameEngine Engine, IContext Context) Stand(Door door)
    {
        var (engine, context) = LiveWorld.Start(door.Game);
        LiveWorld.StandIn(context, door.Game, door.Room);
        if (door.Open is { } open)
            ((IOpenAndClose)LiveWorld.Item(door.Gate)).IsOpen = open;
        return (engine, context);
    }

    private static string FirstSentence(string text)
    {
        var trimmed = text.Trim();
        var end = trimmed.IndexOfAny(['.', '!', '?']);
        return end < 0 ? trimmed : trimmed[..(end + 1)];
    }
}
