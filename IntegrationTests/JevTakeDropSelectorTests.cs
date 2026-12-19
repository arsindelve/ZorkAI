using GameEngine;
using GameEngine.Item.ItemProcessor;
using Model.AIParsing;
using Model.Interface;
using Model.Item;
using Model.Location;
using Planetfall;
using ZorkAI.Jev;
using ZorkAI.OpenAI;
using ZorkOne;
using ZorkOne.Item;
using ZorkOne.Location;

namespace IntegrationTests;

/// <summary>
///     Which objects a take or drop command means, decided in real game state: once by Jev
///     (<see cref="JevTakeDropSelector" />) and once by the GPT list parser the game falls back to, from the same
///     room or inventory. Each answer is graded by the objects its names resolve to in the game, the way
///     <see cref="TakeOrDropInteractionProcessor" /> uses it: exactly the intended objects, nothing extra.
///     <para>
///     The Jev cases need <c>TYPESAFE_API_KEY</c> (skipped without it); the GPT cases need an OpenAI key.
///     </para>
/// </summary>
[TestFixture]
[Explicit("Calls Jev and OpenAI")]
[NonParallelizable] // every case rebuilds the static Repository
public class JevTakeDropSelectorTests
{
    private static readonly Type[] Inventory =
        [typeof(Rope), typeof(NastyKnife), typeof(Lantern), typeof(Sword), typeof(Bottle), typeof(BrownSack), typeof(Leaflet)];

    public static IEnumerable<TestCaseData> TakeCases()
    {
        TestCaseData Take(Type room, string command, params Type[] expected) =>
            new TestCaseData(room, command, expected).SetName($"Take: {command} ({room.Name})");

        yield return Take(typeof(MaintenanceRoom), "take the screwdriver", typeof(Screwdriver));
        yield return Take(typeof(MaintenanceRoom), "take all the tools but don't take the tube",
            typeof(Screwdriver), typeof(Wrench), typeof(ToolChests));
        yield return Take(typeof(MaintenanceRoom), "take the screwdriver and the wrench", typeof(Screwdriver), typeof(Wrench));
        yield return Take(typeof(MaintenanceRoom), "take screwdriver, wrench", typeof(Screwdriver), typeof(Wrench));
        yield return Take(typeof(MaintenanceRoom), "pick up everything except the tube",
            typeof(Screwdriver), typeof(ToolChests), typeof(Wrench));
        yield return Take(typeof(MaintenanceRoom), "pick up everything except the tube and the tool chests, I don't want those",
            typeof(Screwdriver), typeof(Wrench));
        yield return Take(typeof(Attic), "take the rope and the knife", typeof(Rope), typeof(NastyKnife));
        yield return Take(typeof(Attic), "take everything", typeof(Rope), typeof(NastyKnife));
        yield return Take(typeof(Kitchen), "pick up the sack", typeof(BrownSack));
        yield return Take(typeof(Kitchen), "take all but the bottle", typeof(BrownSack));
        yield return Take(typeof(LivingRoom), "take the sword and the lamp", typeof(Sword), typeof(Lantern));
        yield return Take(typeof(LivingRoom), "take sword", typeof(Sword));
        yield return Take(typeof(LivingRoom), "take the lantern", typeof(Lantern));
        yield return Take(typeof(LivingRoom), "take lamp", typeof(Lantern));
        yield return Take(typeof(DamLobby), "take the guidebook and the matchbook", typeof(Guidebook), typeof(Matchbook));
        yield return Take(typeof(Planetfall.Location.Kalamontee.StorageWest), "grab the can and the ladder",
            typeof(Planetfall.Item.Kalamontee.TinCan), typeof(Planetfall.Item.Kalamontee.Ladder));

        // Held out: written after the selector was tuned on the cases above, to check it did not just fit them.
        yield return Take(typeof(Kitchen), "take the bottle", typeof(Bottle));
        yield return Take(typeof(Kitchen), "get the sack and the bottle", typeof(BrownSack), typeof(Bottle));
        yield return Take(typeof(LivingRoom), "take everything but the sword", typeof(Lantern));
        yield return Take(typeof(DamLobby), "take everything", typeof(Guidebook), typeof(Matchbook));
        yield return Take(typeof(MaintenanceRoom), "grab the wrench", typeof(Wrench));
        yield return Take(typeof(MaintenanceRoom), "take the tube", typeof(Tube));
        yield return Take(typeof(Attic), "take all except the rope", typeof(NastyKnife));
    }

    public static IEnumerable<TestCaseData> DropCases()
    {
        TestCaseData Drop(string command, params Type[] expected) =>
            new TestCaseData(command, expected).SetName($"Drop: {command}");

        yield return Drop("drop the leaflet", typeof(Leaflet));
        yield return Drop("drop the weapons", typeof(Sword), typeof(NastyKnife));
        yield return Drop("drop the leaflet and the rope", typeof(Leaflet), typeof(Rope));
        yield return Drop("drop the sack, the knife and the rope", typeof(BrownSack), typeof(NastyKnife), typeof(Rope));
        yield return Drop("drop everything", Inventory);
        yield return Drop("drop all except the leaflet", Inventory.Where(t => t != typeof(Leaflet)).ToArray());
        yield return Drop("put down the rope", typeof(Rope));
        yield return Drop("drop everything except the weapons",
            Inventory.Where(t => t != typeof(Sword) && t != typeof(NastyKnife)).ToArray());
        yield return Drop("drop the lamp", typeof(Lantern));

        // Held out, as above.
        yield return Drop("drop the bottle", typeof(Bottle));
        yield return Drop("drop the light source", typeof(Lantern));
        yield return Drop("drop the sack and the bottle", typeof(BrownSack), typeof(Bottle));
        yield return Drop("drop everything but the lamp and the sword",
            Inventory.Where(t => t != typeof(Lantern) && t != typeof(Sword)).ToArray());
        yield return Drop("drop the paper", typeof(Leaflet));
    }

    [TestCaseSource(nameof(TakeCases))]
    public async Task Jev_Take(Type room, string command, Type[] expected)
    {
        var context = InRoom(room);
        Grade(command, await JevSelector().SelectToTake(command, context), context, take: true, expected);
    }

    [TestCaseSource(nameof(TakeCases))]
    public async Task Gpt_Take(Type room, string command, Type[] expected)
    {
        var context = InRoom(room);
        var names = await Gpt().GetListOfItemsToTake(command, context.CurrentLocation.GetDescriptionForGeneration(context));
        Grade(command, names, context, take: true, expected);
    }

    [TestCaseSource(nameof(DropCases))]
    public async Task Jev_Drop(string command, Type[] expected)
    {
        var context = Carrying();
        Grade(command, await JevSelector().SelectToDrop(command, context), context, take: false, expected);
    }

    [TestCaseSource(nameof(DropCases))]
    public async Task Gpt_Drop(string command, Type[] expected)
    {
        var context = Carrying();
        var names = await Gpt().GetListOfItemsToDrop(command,
            context.ItemListDescription(string.Empty + Environment.NewLine, null));
        Grade(command, names, context, take: false, expected);
    }

    private static void Grade(string command, string[]? names, IContext context, bool take, Type[] expected)
    {
        Assert.That(names, Is.Not.Null, "no answer: check the key, the model and the logs");
        Console.WriteLine($"'{command}' -> [{string.Join(", ", names!.Select(n => $"'{n}'"))}]");

        var resolved = names!
            .Select(n => take ? Repository.GetItemInScope(n, context) : Repository.GetItemInInventory(n, context))
            .Select(item => item?.GetType())
            .ToList();

        resolved.Should().BeEquivalentTo(expected, "each name must resolve to exactly the intended objects");
    }

    private static JevTakeDropSelector JevSelector()
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set");

        return new JevTakeDropSelector(
            new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, () => Task.FromResult<string?>(key)),
            Environment.GetEnvironmentVariable("JEV_MODEL") ?? JevTakeDropSelector.Model);
    }

    private static IAITakeAndAndDropParser Gpt() => new OpenAITakeAndDropListParser(null);

    /// <summary>The player standing in <paramref name="room" />, holding a lit lamp only if the room is dark.</summary>
    private static IContext InRoom(Type room)
    {
        Repository.Reset();
        IContext context = room.Namespace!.StartsWith("Planetfall") ? new PlanetfallContext() : new ZorkIContext();
        context.CurrentLocation = (ILocation)typeof(Repository).GetMethod(nameof(Repository.GetLocation), Type.EmptyTypes)!
            .MakeGenericMethod(room).Invoke(null, null)!;

        if (context.ItIsDarkHere)
        {
            var lamp = Repository.GetItem<Lantern>();
            lamp.IsOn = true;
            context.ItemPlacedHere(lamp);
        }

        return context;
    }

    /// <summary>The player in the (lit) living room carrying the drop cases' inventory, with water in the bottle.</summary>
    private static IContext Carrying()
    {
        var context = InRoom(typeof(LivingRoom));
        foreach (var type in Inventory)
        {
            var item = (IItem)typeof(Repository).GetMethod(nameof(Repository.GetItem), Type.EmptyTypes)!
                .MakeGenericMethod(type).Invoke(null, null)!;
            item.CurrentLocation?.RemoveItem(item);
            context.ItemPlacedHere(item);
        }

        return context;
    }
}
