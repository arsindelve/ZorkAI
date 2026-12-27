using GameEngine;
using GameEngine.Item.ItemProcessor;
using GameEngine.Pronouns;
using Model.AIParsing;
using Model.Intent;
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
///     Which objects a take or drop command means, decided in real game state: by Jev
///     (<see cref="TakeDropSelector" />) and, for a few of the same cases, by the GPT list parser the game
///     falls back to, from the same room or inventory. Each answer is graded by the objects its names resolve to in the game, the way
///     <see cref="TakeOrDropInteractionProcessor" /> uses it: exactly the intended objects, nothing extra.
///     <para>
///     The Jev cases need <c>TYPESAFE_API_KEY</c> (skipped without it); the GPT cases need an OpenAI key.
///     </para>
/// </summary>
[TestFixture]
[Explicit("Calls Jev and OpenAI")]
[NonParallelizable] // every case rebuilds the static Repository
public class TakeDropSelectorTests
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
    }

    /// <summary>
    ///     An open sack on the table, left out of "take all": its contents are still taken, as in the original, where
    ///     TAKE looks inside open containers and BUT removes only the object named (gparser.zil, BUT-MERGE).
    /// </summary>
    [TestCase("take all but the sack")]
    [TestCase("take everything except the sack")]
    public async Task Jev_TakeAllButAnOpenContainer(string command)
    {
        var context = InRoom(typeof(Kitchen));
        Repository.GetItem<BrownSack>().IsOpen = true;

        Grade(command, await JevSelector().SelectToTake(command, context), [typeof(Bottle), typeof(Lunch), typeof(Garlic)]);
    }

    /// <summary>
    ///     Issues #502 and #536: naming something that isn't there must choose nothing, never the one thing that is,
    ///     even when it shares a word ("card"). Nothing but the sword, the sack and the ID card has been loaded, as in a
    ///     game where the player has not found the other cards yet.
    /// </summary>
    [TestCase("take the medicine", false, "medicine")]
    [TestCase("take lower card", false, "lower card")]
    [TestCase("take the kitchen card", false, "kitchen card")]
    [TestCase("take the kitchen access card", false, "kitchen access card")]
    [TestCase("take the blue widget", false)]
    [TestCase("take the rusty spoon", false)]
    [TestCase("drop the canteen", true, "canteen")]
    [TestCase("drop lower card", true, "lower card")]
    [TestCase("drop the kitchen card", true, "kitchen card")]
    [TestCase("drop the shuttle access card", true, "shuttle access card")]
    [TestCase("drop the ladder", true, "ladder")]
    public async Task Jev_NamingSomethingAbsentChoosesNothing(string command, bool drop, params string[] missing)
    {
        // Held: the ID card (drop), or the ID card in the pocket of the uniform (take).
        var context = InRoom(typeof(Planetfall.Location.Kalamontee.StorageWest));
        var idCard = Repository.GetItem<Planetfall.Item.Feinstein.IdCard>();
        Empty(context.CurrentLocation);
        ((ICanContainItems)context.CurrentLocation).ItemPlacedHere(Repository.GetItem<Sword>());
        if (drop)
        {
            context.ItemPlacedHere(idCard);
        }
        else
        {
            var uniform = Repository.GetItem<Planetfall.Item.Feinstein.PatrolUniform>();
            uniform.ItemPlacedHere(idCard);
            context.ItemPlacedHere(uniform);
        }

        Grade(command, drop
            ? await JevSelector().SelectToDrop(command, context)
            : await JevSelector().SelectToTake(command, context), [], missing);
    }

    /// <summary>
    ///     "paper" is the owner's manual, here and in the original (zork1/1dungeon.zil:1102), not the leaflet in hand.
    /// </summary>
    [Test]
    public async Task Jev_ANameThatBelongsToSomethingElseIsThatThing() =>
        Grade("drop the paper", await JevSelector().SelectToDrop("drop the paper", Carrying()), [], "paper");

    private static void Empty(ILocation room)
    {
        foreach (var item in ((ICanContainItems)room).Items.ToList())
            ((ICanContainItems)room).RemoveItem(item);
    }

    /// <summary>One thing here and one not: the game takes or drops the first and says the other is missing.</summary>
    [TestCase("take the sword and the rope", false, "rope")]
    [TestCase("drop the sword and the rope", true, "rope")]
    [TestCase("take the sword but not the rope", false)]
    [TestCase("take the sword off the wall", false)]
    public async Task Jev_SaysWhatIsMissing(string command, bool drop, params string[] missing)
    {
        var context = InRoom(typeof(LivingRoom));
        if (drop)
            context.ItemPlacedHere(Repository.GetItem<Sword>());

        Grade(command, drop
            ? await JevSelector().SelectToDrop(command, context)
            : await JevSelector().SelectToTake(command, context), [typeof(Sword)], missing);
    }

    /// <summary>One card asked for, and two go by the name: both are chosen, as one object, so the game asks.</summary>
    [TestCase("drop the access card", true)]
    [TestCase("drop the card", true)]
    [TestCase("take the access card", false)]
    [TestCase("drop the cards", true, false)]
    [TestCase("drop both cards", true, false)]
    public async Task Jev_OneNameForTwoCards(string command, bool drop, bool oneObject = true)
    {
        var context = InRoom(typeof(Planetfall.Location.Kalamontee.StorageWest));
        var room = (ICanContainItems)context.CurrentLocation;
        foreach (var card in new IItem[]
                 {
                     Repository.GetItem<Planetfall.Item.Kalamontee.Admin.KitchenAccessCard>(),
                     Repository.GetItem<Planetfall.Item.Kalamontee.Admin.UpperElevatorAccessCard>()
                 })
            (drop ? context : room).ItemPlacedHere(card);

        var choice = drop
            ? await JevSelector().SelectToDrop(command, context)
            : await JevSelector().SelectToTake(command, context);

        Assert.That(choice, Is.Not.Null, "no answer: check the key, the model and the logs");
        choice!.Items.Should().HaveCount(2);
        choice.OneObject.Should().Be(oneObject);
    }

    /// <summary>What is in the sack in the player's hand can be taken by name, on its own or with other things.</summary>
    [TestCase("take the lunch", typeof(Lunch))]
    [TestCase("take the lunch and the garlic", typeof(Lunch), typeof(Garlic))]
    [TestCase("take the bottle and the lunch", typeof(Bottle), typeof(Lunch))]
    [TestCase("take everything", typeof(Bottle))]
    public async Task Jev_TakeFromAHeldContainer(string command, params Type[] expected)
    {
        var context = InRoom(typeof(Kitchen));
        var sack = Repository.GetItem<BrownSack>();
        sack.CurrentLocation?.RemoveItem(sack);
        sack.IsOpen = true;
        context.ItemPlacedHere(sack);

        Grade(command, await JevSelector().SelectToTake(command, context), expected);
    }

    /// <summary>With the lower card elsewhere, plain "card" still means the ID card in hand.</summary>
    [TestCase("drop the card")]
    [TestCase("drop the id card")]
    public async Task Jev_DropTheCardThatIsHeld(string command)
    {
        var context = InRoom(typeof(Planetfall.Location.Kalamontee.StorageWest));
        context.ItemPlacedHere(Repository.GetItem<Planetfall.Item.Feinstein.IdCard>());
        context.ItemPlacedHere(Repository.GetItem<Sword>());

        Grade(command, await JevSelector().SelectToDrop(command, context), [typeof(Planetfall.Item.Feinstein.IdCard)]);
    }

    /// <summary>The sack on its own must not bring its contents: they come along inside it.</summary>
    [Test]
    public async Task Jev_TakeAnOpenContainer()
    {
        var context = InRoom(typeof(Kitchen));
        Repository.GetItem<BrownSack>().IsOpen = true;

        Grade("take the sack", await JevSelector().SelectToTake("take the sack", context), [typeof(BrownSack)]);
    }

    /// <summary>The run is over ("examine sack" ended it): "them" is the sack, not everything held.</summary>
    [Ignore("\"them\" is not understood yet")]
    [Test]
    public async Task Jev_DropThemAfterTheRunIsOver()
    {
        var context = AfterARun(dropped: false, alsoSword: true);
        context.LastNoun = "sack";
        context.LastInput = "examine sack";
        context.LastResponse = "The brown sack is closed. ";

        var pronouns = await ResolvePronouns("drop them", context);
        Grade("drop them", await JevSelector().SelectToDrop("drop them", context, pronouns), [typeof(BrownSack)]);
    }

    /// <summary>
    ///     Issue #626 in Planetfall, through the pronoun resolver: the ID card in hand, then the upper elevator and
    ///     kitchen cards taken. "them" is those two, though the ID card is a card as well.
    /// </summary>
    [Ignore("\"them\" is not understood yet")]
    [TestCase("drop them")]
    [TestCase("put them down")]
    public async Task Jev_ThemIsTheRun_NotAnotherObjectLikeIt(string command)
    {
        var context = InRoom(typeof(Planetfall.Location.Kalamontee.StorageWest));
        context.ItemPlacedHere(Repository.GetItem<Planetfall.Item.Feinstein.IdCard>());
        foreach (var card in new IItem[]
                 {
                     Repository.GetItem<Planetfall.Item.Kalamontee.Admin.UpperElevatorAccessCard>(),
                     Repository.GetItem<Planetfall.Item.Kalamontee.Admin.KitchenAccessCard>()
                 })
        {
            context.ItemPlacedHere(card);
            context.LastNoun = card.NounsForMatching[0];
        }

        context.LastInput = "take kitchen card";
        context.LastResponse = "Taken. ";

        var answers = await new ScopedPronounResolver(LiveJev()).ResolveAsync(PronounScope.Build(command, context));

        Assert.That(answers, Is.Not.Null, "no answer: check the key, the model and the logs");
        Console.WriteLine($"'{command}' -> {answers!.Single().Value} ({answers!.Single().Why})");
        answers!.Single().Objects.Should().BeEquivalentTo("upper_elevator_access_card", "kitchen_access_card");
    }

    /// <summary>The same, for the run in the issue itself, and for "it", which is only the last of them.</summary>
    [TestCase("drop them", "brown_sack", "bottle", Ignore = "\"them\" is not understood yet")]
    [TestCase("put them down", "brown_sack", "bottle", Ignore = "\"them\" is not understood yet")]
    [TestCase("drop it", "bottle")]
    public async Task Jev_PronounAfterTakingTwoThings(string command, params string[] expected)
    {
        var query = PronounScope.Build(command, AfterARun(dropped: false, alsoSword: true));

        var answers = await new ScopedPronounResolver(LiveJev()).ResolveAsync(query);

        Assert.That(answers, Is.Not.Null, "no answer: check the key, the model and the logs");
        Console.WriteLine($"'{command}' -> {answers!.Single().Value} ({answers!.Single().Why})");
        answers!.Single().Objects.Should().BeEquivalentTo(expected);
    }

    /// <summary>The run must not swallow a command that fits only part of it: the candles, or ask, never the leaflet.</summary>
    [Ignore("\"them\" is not understood yet")]
    [Test]
    public async Task Jev_LightThem_IsNeverTheWholeRun()
    {
        var context = InRoom(typeof(Kitchen));
        foreach (var item in new IItem[] { Repository.GetItem<Candles>(), Repository.GetItem<Leaflet>() })
        {
            item.CurrentLocation?.RemoveItem(item);
            context.ItemPlacedHere(item);
            context.LastNoun = item.NounsForMatching[0];
        }

        context.LastInput = "take leaflet";
        context.LastResponse = "Taken. ";

        var answers = await new ScopedPronounResolver(LiveJev()).ResolveAsync(PronounScope.Build("light them", context));

        Assert.That(answers, Is.Not.Null, "no answer: check the key, the model and the logs");
        Console.WriteLine($"'light them' -> {answers!.Single().Value} ({answers!.Single().Why})");
        answers!.Single().Objects.Should().NotContain("leaflet");
    }

    [TestCaseSource(nameof(TakeCases))]
    public async Task Jev_Take(Type room, string command, Type[] expected)
    {
        var context = InRoom(room);
        Grade(command, await JevSelector().SelectToTake(command, context), expected);
    }

    /// <summary>
    ///     The commands the GPT list parser is graded on. It only runs when Jev gives no answer, and each case
    ///     is a paid OpenAI call, so it gets the few that are hard (exceptions, groups, a synonym) rather than
    ///     every case Jev gets. The pronoun cases are Jev's alone: the list parser is never told what a
    ///     pronoun stands for.
    /// </summary>
    private static readonly string[] FallbackCommands =
    [
        "take all the tools but don't take the tube",
        "pick up everything except the tube and the tool chests, I don't want those",
        "take the sword and the lamp",
        "take lamp",
        "drop the weapons",
        "drop the sack, the knife and the rope",
        "drop everything",
        "drop all except the leaflet"
    ];

    // Named apart from Jev's cases: a case's name is its identity in the saved results.
    public static IEnumerable<TestCaseData> FallbackTakeCases() =>
        TakeCases().Where(c => FallbackCommands.Contains((string)c.Arguments[1]!))
            .Select(c => new TestCaseData(c.Arguments).SetName("GPT fallback " + c.TestName));

    public static IEnumerable<TestCaseData> FallbackDropCases() =>
        DropCases().Where(c => FallbackCommands.Contains((string)c.Arguments[0]!))
            .Select(c => new TestCaseData(c.Arguments).SetName("GPT fallback " + c.TestName));

    [TestCaseSource(nameof(FallbackTakeCases))]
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
        Grade(command, await JevSelector().SelectToDrop(command, context), expected);
    }

    [TestCaseSource(nameof(FallbackDropCases))]
    public async Task Gpt_Drop(string command, Type[] expected)
    {
        var context = Carrying();
        var names = await Gpt().GetListOfItemsToDrop(command,
            context.ItemListDescription(string.Empty + Environment.NewLine, null));
        Grade(command, names, context, take: false, expected);
    }

    /// <summary>
    ///     Issue #626: pronouns after a run of takes or drops. In the kitchen, holding the lamp (and, when
    ///     <c>alsoSword</c>, the sword), the player took the sack and then the bottle, or dropped them, as the game
    ///     records it: "them" is that run, "it" the bottle.
    /// </summary>
    public static IEnumerable<TestCaseData> PronounCases()
    {
        TestCaseData Case(string command, bool dropped, bool alsoSword, params Type[] expected)
        {
            var data = new TestCaseData(command, dropped, alsoSword, expected)
                .SetName($"Pronoun: {command} after {(dropped ? "dropping" : "taking")} sack, bottle" +
                         $"{(alsoSword ? " (holding lamp, sword)" : " (holding lamp)")}");
            return command.Contains("them") ? data.Ignore("\"them\" is not understood yet") : data;
        }

        yield return Case("drop them", false, false, typeof(BrownSack), typeof(Bottle));
        yield return Case("drop them", false, true, typeof(BrownSack), typeof(Bottle));
        yield return Case("put them down", false, true, typeof(BrownSack), typeof(Bottle));
        yield return Case("drop it", false, true, typeof(Bottle));
        yield return Case("take them", true, false, typeof(BrownSack), typeof(Bottle));
        yield return Case("pick them up", true, true, typeof(BrownSack), typeof(Bottle));
        yield return Case("take it", true, true, typeof(Bottle));
    }

    [TestCaseSource(nameof(PronounCases))]
    public async Task Jev_Pronoun(string command, bool dropped, bool alsoSword, Type[] expected)
    {
        var context = AfterARun(dropped, alsoSword);
        var selector = JevSelector();
        var pronouns = await ResolvePronouns(command, context);
        Grade(command, dropped
            ? await selector.SelectToTake(command, context, pronouns)
            : await selector.SelectToDrop(command, context, pronouns), expected);
    }

    private static IContext AfterARun(bool dropped, bool alsoSword)
    {
        var context = InRoom(typeof(Kitchen));
        var kitchen = (ICanContainItems)context.CurrentLocation;
        foreach (var held in alsoSword ? new IItem[] { Repository.GetItem<Lantern>(), Repository.GetItem<Sword>() }
                     : [Repository.GetItem<Lantern>()])
        {
            held.CurrentLocation?.RemoveItem(held);
            context.ItemPlacedHere(held);
        }

        foreach (var item in new IItem[] { Repository.GetItem<BrownSack>(), Repository.GetItem<Bottle>() })
        {
            if (!dropped)
            {
                kitchen.RemoveItem(item);
                context.ItemPlacedHere(item);
            }

            context.LastNoun = item.NounsForMatching[0];
        }

        context.LastInput = dropped ? "drop bottle" : "take bottle";
        context.LastResponse = dropped ? "Dropped" : "Taken.";
        return context;
    }

    /// <summary>Jev's answer is the objects themselves.</summary>
    private static void Grade(string command, TakeDropChoice? choice, Type[] expected, params string[] missing)
    {
        Assert.That(choice, Is.Not.Null, "no answer: check the key, the model and the logs");
        Console.WriteLine($"'{command}' -> [{string.Join(", ", choice!.Items.Select(i => i.GetType().Name))}]" +
                          $", missing [{string.Join(", ", choice.Missing)}], one object: {choice.OneObject}");
        choice.Items.Select(i => i.GetType()).Should().BeEquivalentTo(expected);
        choice.Missing.Should().BeEquivalentTo(missing);
        if (expected.Length > 1)
            choice.OneObject.Should().BeFalse("the game would ask which one");
    }

    /// <summary>What the engine passes the selector for a command with a pronoun: the live resolver's answer.</summary>
    private static async Task<PronounMeanings?> ResolvePronouns(string command, IContext context)
    {
        var query = PronounScope.Build(command, context);
        var answers = await new ScopedPronounResolver(LiveJev()).ResolveAsync(query);
        Assert.That(answers, Is.Not.Null, "no answer: check the key, the model and the logs");
        Console.WriteLine($"'{command}': {string.Join("; ", answers!.Select(a => $"{a.Value} ({a.Why})"))}");
        return PronounOutcome.From(query, answers!).Meanings;
    }

    /// <summary>GPT's answer is names, which the take/drop code looks up.</summary>
    private static void Grade(string command, string[] names, IContext context, bool take, Type[] expected)
    {
        Console.WriteLine($"'{command}' -> [{string.Join(", ", names.Select(n => $"'{n}'"))}]");

        var resolved = names
            .Select(n => take ? Repository.GetItemInScope(n, context) : Repository.GetItemInInventory(n, context))
            .Select(item => item?.GetType())
            .ToList();

        resolved.Should().BeEquivalentTo(expected, "each name must resolve to exactly the intended objects");
    }

    private static TakeDropSelector JevSelector() =>
        new(LiveJev(), Environment.GetEnvironmentVariable("JEV_MODEL") ?? TakeDropSelector.Model);

    private static JevClient LiveJev()
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set");

        return new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) },
            () => Task.FromResult<string?>(key));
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
