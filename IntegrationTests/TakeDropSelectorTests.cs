using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Moq;
using GameEngine;
using GameEngine.Item.ItemProcessor;
using GameEngine.Pronouns;
using Model.AIParsing;
using Model.Intent;
using Model.Interaction;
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
///     (<see cref="TakeDropSelector" />) and once by the GPT list parser the game falls back to, from the same
///     room or inventory. Each answer is graded by the objects its names resolve to in the game, the way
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

    /// <summary>The same for GPT, shown the list of objects: it must give the name back, not the one object there.</summary>
    [TestCase("take the medicine", false)]
    [TestCase("take lower card", false)]
    [TestCase("take the kitchen card", false)]
    [TestCase("take the kitchen access card", false)]
    [TestCase("take the blue widget", false)]
    [TestCase("take the rusty spoon", false)]
    [TestCase("take xyzzy", false)]
    [TestCase("drop the canteen", true)]
    [TestCase("drop lower card", true)]
    [TestCase("drop the kitchen card", true)]
    [TestCase("drop the shuttle access card", true)]
    [TestCase("drop the ladder", true)]
    [TestCase("drop xyzzy", true)]
    public async Task Gpt_NamingSomethingAbsentChoosesNothing(string command, bool drop)
    {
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

        await GradeGpt(context, command, take: !drop, pronouns: null, []);
    }

    /// <summary>A word for a kind of thing is not a name, and still says which: GPT picks them from the list.</summary>
    [TestCase("drop the weapon", typeof(Sword))]
    [TestCase("drop the food", typeof(Lunch))]
    public async Task Gpt_DropsWhatAWordForAKindOfThingMeans(string command, Type expected)
    {
        var context = InRoom(typeof(LivingRoom));
        foreach (var item in new IItem[] { Repository.GetItem<Sword>(), Repository.GetItem<Lunch>(), Repository.GetItem<Leaflet>() })
        {
            item.CurrentLocation?.RemoveItem(item);
            context.ItemPlacedHere(item);
        }

        await GradeGpt(context, command, take: false, pronouns: null, [expected]);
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

    /// <summary>The same for the GPT list parser, which Jev's silence leaves the command to: it asks, or acts on both.</summary>
    [TestCase("drop the access card", true)]
    [TestCase("drop the card", true)]
    [TestCase("take the access card", false)]
    [TestCase("take a card", false)]
    [TestCase("drop the cards", true, false)]
    [TestCase("drop both cards", true, false)]
    [TestCase("take the cards", false, false)]
    public async Task Gpt_OneNameForTwoCards(string command, bool drop, bool asks = true)
    {
        var context = InRoom(typeof(Planetfall.Location.Kalamontee.StorageWest));
        var room = (ICanContainItems)context.CurrentLocation;
        var cards = new IItem[]
        {
            Repository.GetItem<Planetfall.Item.Kalamontee.Admin.KitchenAccessCard>(),
            Repository.GetItem<Planetfall.Item.Kalamontee.Admin.UpperElevatorAccessCard>()
        };
        foreach (var card in cards)
            (drop ? context : room).ItemPlacedHere(card);

        var processor = new TakeOrDropInteractionProcessor(Gpt());
        var narrator = new Mock<IGenerationClient>();
        var (result, reply) = drop
            ? await processor.Process(new DropIntent { OriginalInput = command, Noun = NounOf(command) }, context, narrator.Object)
            : await processor.Process(new TakeIntent { OriginalInput = command, Noun = NounOf(command) }, context, narrator.Object);
        Console.WriteLine($"'{command}' -> {result?.GetType().Name}: {reply}");

        var held = cards.Count(context.Items.Contains);
        if (asks)
        {
            result.Should().BeOfType<DisambiguationInteractionResult>("one card is wanted and two go by the name");
            held.Should().Be(drop ? 2 : 0, "nothing moves until the player says which");
        }
        else
        {
            held.Should().Be(drop ? 0 : 2, "both were asked for");
        }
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

    [TestCaseSource(nameof(TakeCases))]
    public async Task Gpt_Take(Type room, string command, Type[] expected)
    {
        await GradeGpt(InRoom(room), command, take: true, pronouns: null, expected);
    }

    [TestCaseSource(nameof(DropCases))]
    public async Task Jev_Drop(string command, Type[] expected)
    {
        var context = Carrying();
        Grade(command, await JevSelector().SelectToDrop(command, context), expected);
    }

    [TestCaseSource(nameof(DropCases))]
    public async Task Gpt_Drop(string command, Type[] expected)
    {
        await GradeGpt(Carrying(), command, take: false, pronouns: null, expected);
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

    [TestCaseSource(nameof(PronounCases))]
    public async Task Gpt_Pronoun(string command, bool dropped, bool alsoSword, Type[] expected)
    {
        var context = AfterARun(dropped, alsoSword);
        var (handedOn, meanings) = await AsTheEngineHandsItOn(command, context);
        await GradeGpt(context, handedOn, take: dropped, meanings, expected);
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

    /// <summary>The command as the engine hands it on once the pronouns are settled ("drop bottle"), and what they meant.</summary>
    private static async Task<(string Command, PronounMeanings? Meanings)> AsTheEngineHandsItOn(string command,
        IContext context)
    {
        var query = PronounScope.Build(command, context);
        var answers = await new ScopedPronounResolver(LiveJev()).ResolveAsync(query);
        Assert.That(answers, Is.Not.Null, "no answer: check the key, the model and the logs");
        var outcome = PronounOutcome.From(query, answers!);
        return (outcome.Command, outcome.Meanings);
    }

    /// <summary>
    ///     GPT's answer is names, so it is graded the way the game uses it when Jev has no answer: the command goes
    ///     through the take/drop code with no selector, and what counts is what the game then tries to take or drop.
    ///     (Tried, not managed: the tool chests crumble when touched, and are still what "everything" asked for.)
    /// </summary>
    private static async Task GradeGpt(IContext context, string command, bool take, PronounMeanings? pronouns,
        Type[] expected)
    {
        var listParser = new Mock<IAITakeAndAndDropParser>();
        listParser.Setup(p => p.GetListOfItemsToTake(It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string input, string listing) => Answer(Gpt().GetListOfItemsToTake(input, listing), listing));
        listParser.Setup(p => p.GetListOfItemsToDrop(It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string input, string listing) => Answer(Gpt().GetListOfItemsToDrop(input, listing), listing));
        var narrator = new Mock<IGenerationClient>();
        narrator.Setup(c => c.GenerateNarration(It.IsAny<Request>(), It.IsAny<string>())).ReturnsAsync("NARRATOR");

        var reach = (take ? TakeDropSelector.Listing(true, command, context, pronouns).Objects.Select(line => line.Item)
            : context.Items).ToList();
        var before = context.Items.ToList();
        var processor = new TakeOrDropInteractionProcessor(listParser.Object);
        var (_, reply) = take
            ? await processor.Process(new TakeIntent { OriginalInput = command, Noun = NounOf(command), Pronouns = pronouns },
                context, narrator.Object)
            : await processor.Process(new DropIntent { OriginalInput = command, Noun = NounOf(command), Pronouns = pronouns },
                context, narrator.Object);
        Console.WriteLine(reply);

        // One object has a one-line answer and nothing to tell it by but what moved; several are answered by name.
        var moved = (take ? context.Items.Except(before) : before.Except(context.Items)).ToList();
        var answered = reach.Where(item => (reply ?? "").Contains($"{item.Name}: ")).ToList();
        moved.Union(answered).Select(item => item.GetType()).Should().BeEquivalentTo(expected,
            "exactly these must be " + (take ? "taken" : "dropped"));

        async Task<TakeDropNames> Answer(Task<TakeDropNames> names, string listing)
        {
            var answer = await names;
            Console.WriteLine($"'{command}' from:\n{listing}\n-> [{string.Join(", ", answer.Select(n => $"'{n}'"))}], one object: {answer.OneObject}");
            return answer;
        }
    }

    /// <summary>The noun the command parser would hand over: the command without its verb.</summary>
    private static string NounOf(string command) =>
        System.Text.RegularExpressions.Regex.Replace(command, "^(take|get|grab|pick up|drop|put down|put)\\s+", "")
            .Replace(" down", "").Replace(" up", "").Trim();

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
