using GameEngine;
using Model.Interface;
using Model.Location;
using Planetfall.Item.Kalamontee;
using Planetfall.Location.Feinstein;
using Planetfall.Location.Kalamontee;
using Planetfall.Location.Kalamontee.Dorm;
using ZorkOne.Item;
using ZorkOne.Location;
using ZorkOne.Location.RiverLocation;

namespace IntegrationTests.Outcomes;

/// <summary>
///     The things a player gets into and out of (the boat, the bunk, the escape pod's webbing), by whether the player
///     ends up in them. Each is said every way a player would say it, through the live parser.
///     <para>
///     When a case fails, pin the parser's shape in a unit test and fix the cause in the shared handling of getting in
///     and out, not with one more phrase in a list.
///     </para>
/// </summary>
[TestFixture]
[Explicit("Calls the live OpenAI command parser and Jev")]
[Category("LiveOutcomes")]
[NonParallelizable]
public class VehiclesLiveTests
{
    [TearDown]
    public void TearDown() => Repository.Reset();

    public sealed record Vehicle(string Name, Game Game, Type Room, string Said, string[] AlsoIn, string[] AlsoOut)
    {
        public override string ToString() => Name;
    }

    // A bare "exit" or "leave" gets out of the boat (V-EXIT, zork1/gverbs.zil:632-636). In Planetfall the same
    // words are a walk out of the room (V-EXIT, planetfall/verbs.zil:1328), so they are the boat's alone.
    private static readonly Vehicle Boat = new("Zork boat", Game.Zork, typeof(DamBase), "boat", [], ["exit", "leave"]);

    private static readonly Vehicle Bunk = new("Planetfall bunk", Game.Planetfall, typeof(DormA), "bed",
        ["lie down", "go to bed", "lie down on the bed", "get in bed"], ["get out of bed"]);

    private static readonly Vehicle Webbing = new("Planetfall webbing", Game.Planetfall, typeof(EscapePod), "webbing",
        ["sit down", "sit in the webbing", "strap myself into the webbing"], []);

    private static readonly Vehicle[] Vehicles = [Boat, Bunk, Webbing];

    private static readonly string[] In =
    [
        "get in the {0}", "get into the {0}", "enter the {0}", "climb into the {0}", "board the {0}", "go in the {0}",
        "hop in the {0}", "get on the {0}", "climb in the {0}"
    ];

    private static readonly string[] Out =
    [
        "get out", "get out of the {0}", "exit the {0}", "leave the {0}", "climb out of the {0}", "disembark",
        "get off the {0}", "stand up", "get up"
    ];

    public static IEnumerable<TestCaseData> GettingIn() =>
        Vehicles.SelectMany(vehicle => In.Select(p => string.Format(p, vehicle.Said)).Concat(vehicle.AlsoIn)
            .Select(command => new TestCaseData(vehicle, command).SetName($"{vehicle}, in: {command}")));

    public static IEnumerable<TestCaseData> GettingOut() =>
        Vehicles.SelectMany(vehicle => Out.Select(p => string.Format(p, vehicle.Said)).Concat(vehicle.AlsoOut)
            .Select(command => new TestCaseData(vehicle, command).SetName($"{vehicle}, out: {command}")));

    [TestCaseSource(nameof(GettingIn))]
    public async Task EndsUpInIt(Vehicle vehicle, string command)
    {
        var (engine, context) = Beside(vehicle);

        await LiveGame.Play(engine, command);

        IsIn(vehicle, context).Should().BeTrue($"\"{command}\" gets the player into the {vehicle.Said}");
    }

    [TestCaseSource(nameof(GettingOut))]
    public async Task EndsUpOutOfIt(Vehicle vehicle, string command)
    {
        var (engine, context) = Inside(vehicle);

        await LiveGame.Play(engine, command);

        IsIn(vehicle, context).Should().BeFalse($"\"{command}\" gets the player out of the {vehicle.Said}");
        context.CurrentLocation.Should().BeOfType(vehicle.Room, "getting out leaves the player where the thing is");
    }

    /// <summary>Said a second time, getting in changes nothing, and neither does getting out when not in.</summary>
    [TestCaseSource(nameof(Vehicles))]
    public async Task GettingInTwice_StaysIn(Vehicle vehicle)
    {
        var (engine, context) = Inside(vehicle);

        await LiveGame.Play(engine, $"get in the {vehicle.Said}");

        IsIn(vehicle, context).Should().BeTrue();
    }

    [TestCaseSource(nameof(Vehicles))]
    public async Task GettingOutWhenNotIn_StaysPut(Vehicle vehicle)
    {
        var (engine, context) = Beside(vehicle);

        await LiveGame.Play(engine, $"get out of the {vehicle.Said}");

        IsIn(vehicle, context).Should().BeFalse();
        context.CurrentLocation.Should().BeOfType(vehicle.Room);
    }

    /// <summary>
    ///     Moving while seated: however the direction is said, the player ends up where the bare direction word puts
    ///     them, in or out of the vehicle as it does.
    /// </summary>
    [TestCase("north", "go north")]
    [TestCase("north", "walk north")]
    [TestCase("north", "head to the north")]
    [TestCase("up", "go up")]
    [TestCase("out", "go out")]
    [TestCase("out", "go outside")]
    public async Task MovingWhileSeated_GoesWhereTheDirectionDoes(string direction, string command)
    {
        foreach (var vehicle in Vehicles)
        {
            var (byWord, expected) = Inside(vehicle);
            await LiveGame.Play(byWord, direction);
            var (where, seated) = (expected.CurrentLocation.GetType(), IsIn(vehicle, expected));

            var (engine, context) = Inside(vehicle);
            await LiveGame.Play(engine, command);

            context.CurrentLocation.GetType().Should().Be(where, $"{vehicle}: \"{command}\" is \"{direction}\"");
            IsIn(vehicle, context).Should().Be(seated, $"{vehicle}: \"{command}\" is \"{direction}\"");
        }
    }

    /// <summary>The boat is carried: it has to be put down before it can be boarded.</summary>
    [TestCase("get in the boat")]
    [TestCase("board the boat")]
    [TestCase("enter the boat")]
    public async Task BoardingTheBoatInHand_DoesNotSeatThePlayer(string command)
    {
        var (engine, context) = Beside(Boat);
        LiveGame.Put(context, Repository.GetItem<PileOfPlastic>());

        var reply = await LiveGame.Play(engine, command);

        IsIn(Boat, context).Should().BeFalse(reply);
        context.CurrentLocation.Should().BeOfType<DamBase>();
    }

    /// <summary>Launching from the shore puts the boat, with the player in it, on the river.</summary>
    [TestCase("launch")]
    [TestCase("launch the boat")]
    [TestCase("launch boat")]
    [TestCase("push off from the shore")]
    [TestCase("set off down the river in the boat")]
    public async Task LaunchingTheBoat_PutsItOnTheRiver(string command)
    {
        var (engine, context) = Inside(Boat);

        var reply = await LiveGame.Play(engine, command);

        context.CurrentLocation.Should().BeAssignableTo<FrigidRiverBase>(reply);
        IsIn(Boat, context).Should().BeTrue(reply);
    }

    /// <summary>On the river, getting out would be fatal, and is refused however it is said.</summary>
    [TestCase("get out")]
    [TestCase("get out of the boat")]
    [TestCase("leave the boat")]
    [TestCase("exit")]
    [TestCase("climb out of the boat")]
    public async Task GettingOutOnTheRiver_IsRefused(string command)
    {
        var (engine, context) = Inside(Boat);
        await LiveGame.Play(engine, "launch");
        var river = context.CurrentLocation.GetType();
        river.Should().BeAssignableTo<FrigidRiverBase>();

        var reply = await LiveGame.Play(engine, command);

        IsIn(Boat, context).Should().BeTrue(reply);
        context.CurrentLocation.Should().BeAssignableTo<FrigidRiverBase>(reply);
        reply.Should().Contain("fatal");
    }

    private static (IGameEngine Engine, IContext Context) Beside(Vehicle vehicle)
    {
        var (engine, context) = LiveWorld.Start(vehicle.Game);
        LiveWorld.StandIn(context, vehicle.Game, vehicle.Room);
        if (vehicle == Boat)
            Repository.GetItem<PileOfPlastic>().IsInflated = true;
        return (engine, context);
    }

    /// <summary>In it the way the game itself puts the player in it.</summary>
    private static (IGameEngine Engine, IContext Context) Inside(Vehicle vehicle)
    {
        var (engine, context) = Beside(vehicle);
        if (vehicle == Bunk)
        {
            var inBed = Repository.GetLocation<BedLocation>();
            inBed.ParentLocation = context.CurrentLocation;
            context.CurrentLocation = inBed;
            Repository.GetItem<Bed>().GetIn(context);
        }
        else
        {
            ISubLocation seat = vehicle == Boat ? Repository.GetItem<PileOfPlastic>() : Repository.GetItem<SafetyWeb>();
            seat.GetIn(context);
        }

        IsIn(vehicle, context).Should().BeTrue("the test starts with the player in it");
        return (engine, context);
    }

    private static bool IsIn(Vehicle vehicle, IContext context) =>
        vehicle == Bunk
            ? context.CurrentLocation is BedLocation
            : context.CurrentLocation.SubLocation is not null;
}
