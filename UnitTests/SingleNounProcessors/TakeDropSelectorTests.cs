using GameEngine;
using GameEngine.Item;
using GameEngine.Item.ItemProcessor;
using Model.AIGeneration;
using Model.AIParsing;
using Model.Intent;
using Model.Interface;
using Model.Item;
using UnitTests.Pronouns;
using ZorkAI.Jev;
using ZorkOne;

namespace UnitTests.SingleNounProcessors;

public class TakeDropSelectorTests
{
    private Mock<IAITakeAndAndDropParser> _gpt = null!;

    [SetUp]
    public void SetUp()
    {
        Repository.Reset();
        _gpt = new Mock<IAITakeAndAndDropParser>();
        _gpt.Setup(p => p.GetListOfItemsToTake(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync([]);
        _gpt.Setup(p => p.GetListOfItemsToDrop(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync([]);
    }

    [TearDown]
    public void TearDown() => Repository.Reset();

    /// <summary>Says yes (0.9) to every object whose question mentions one of <paramref name="yes" />, no (0.1) otherwise.</summary>
    private static FakeJev SayingYesTo(params string[] yes) =>
        new((_, q) => new JevAnswer("noul", yes.Any(y => q.Instructions.Contains(y)) ? 0.9 : 0.1, null, null, null, "{}"));

    private static FakeJev NoAnswer() => new((_, _) => null);

    private static ZorkIContext InKitchen() => new() { CurrentLocation = Repository.GetLocation<Kitchen>() };

    [Test]
    public async Task Should_AskOnlyAboutObjectsThePlayerCouldPickUp_When_Taking()
    {
        // The kitchen has the sack and the bottle on the table, the window (fixed), and the lunch, garlic and water
        // shut away inside the sack and bottle. Only the first two can be picked up.
        var questions = new List<string>();
        var jev = new FakeJev((_, q) =>
        {
            questions.Add(q.Instructions);
            return new JevAnswer("noul", 0.1, null, null, null, "{}");
        });

        await new TakeDropSelector(jev).SelectToTake("take everything", InKitchen());

        questions.Should().HaveCount(2);
        questions.Should().ContainSingle(q => q.Contains("brown sack"));
        questions.Should().ContainSingle(q => q.Contains("glass bottle"));
    }

    [Test]
    public async Task Should_NotOfferWhatThePlayerAlreadyHolds_When_Taking()
    {
        var context = InKitchen();
        var sack = Repository.GetItem<BrownSack>();
        ((ICanContainItems)context.CurrentLocation).RemoveItem(sack);
        context.ItemPlacedHere(sack);
        var questions = new List<string>();
        var jev = new FakeJev((_, q) =>
        {
            questions.Add(q.Instructions);
            return new JevAnswer("noul", 0.9, null, null, null, "{}");
        });

        await new TakeDropSelector(jev).SelectToTake("take everything", context);

        questions.Should().ContainSingle().Which.Should().Contain("glass bottle");
    }

    [Test]
    public async Task Should_NotOfferWhatIsInsideAContainerThePlayerHolds_When_Taking()
    {
        // "take all" leaves the contents of the player's own sack alone, and so must "take everything but the
        // bottle": only what is in the room is offered, not the lunch and garlic in the open sack in their hands.
        var context = InKitchen();
        var sack = Repository.GetItem<BrownSack>();
        ((ICanContainItems)context.CurrentLocation).RemoveItem(sack);
        context.ItemPlacedHere(sack);
        sack.IsOpen = true;

        var questions = await QuestionsFor("take everything but the bottle", context, drop: false);

        questions.Should().ContainSingle().Which.Should().Contain("glass bottle");
    }

    [Test]
    public async Task Should_RefuseAFixedObjectThePlayerNames_When_TheyAskForItAmongOthers()
    {
        // "take the rug and the sword": the rug cannot be taken, but the player asked for it, so they hear why
        // rather than a bare "Taken." for the sword. A fixed object is offered only when the command names it, so
        // "take everything" still never sweeps it up.
        var context = new ZorkIContext { CurrentLocation = Repository.GetLocation<LivingRoom>() };
        var processor = new TakeOrDropInteractionProcessor(_gpt.Object,
            new TakeDropSelector(SayingYesTo("rug", "sword")));

        var (_, message) = await processor.Process(
            new TakeIntent { OriginalInput = "take the rug and the sword", Noun = "rug" }, context,
            Mock.Of<IGenerationClient>());

        context.Items.Should().ContainSingle().Which.Should().BeOfType<Sword>();
        message.Should().Contain(Repository.GetItem<Rug>().CannotBeTakenDescription);
        (await QuestionsFor("take everything", context, drop: false)).Should().NotContain(q => q.Contains("rug"));
    }

    [Test]
    public async Task Should_NameTheContainerAnItemIsIn_When_TheContainerHasNoName()
    {
        var context = InKitchen();
        var crate = new UnnamedCrate { IsOpen = true };
        ((ICanContainItems)context.CurrentLocation).ItemPlacedHere(crate);
        var garlic = Repository.GetItem<Garlic>();
        (garlic.CurrentLocation as ICanContainItems)?.RemoveItem(garlic);
        crate.ItemPlacedHere(garlic);

        var questions = await QuestionsFor("take the garlic", context, drop: false);

        questions.Should().ContainSingle(q => q.Contains("garlic")).Which.Should().Contain(", in the crate?");
    }

    /// <summary>An open crate whose name is empty, so a description has to fall back to its noun.</summary>
    private class UnnamedCrate : OpenAndCloseContainerBase
    {
        public override string[] NounsForMatching => ["crate"];

        public override string Name => "";

        public override void Init()
        {
        }
    }

    [Test]
    public async Task Should_ReturnANounThatFindsEachChosenObject()
    {
        var context = InKitchen();

        var names = await new TakeDropSelector(SayingYesTo("brown sack", "glass bottle")).SelectToTake("take all", context);

        names!.Select(n => Repository.GetItemInScope(n, context)).Should()
            .BeEquivalentTo(new IItem[] { Repository.GetItem<BrownSack>(), Repository.GetItem<Bottle>() });
    }

    [TestCase(0.49, false)]
    [TestCase(0.5, true)]
    public async Task Should_ChooseAnObjectAtHalfOrAbove(double p, bool chosen)
    {
        var jev = new FakeJev((_, q) =>
            new JevAnswer("noul", q.Instructions.Contains("brown sack") ? p : 0.0, null, null, null, "{}"));

        var names = await new TakeDropSelector(jev).SelectToTake("take the sack", InKitchen());

        names.Should().HaveCount(chosen ? 1 : 0);
    }

    [Test]
    public async Task Should_AskAboutWhatThePlayerHolds_When_Dropping()
    {
        var context = InKitchen();
        var leaflet = Repository.GetItem<Leaflet>();
        context.ItemPlacedHere(leaflet);
        context.ItemPlacedHere(Repository.GetItem<Sword>());

        var names = await new TakeDropSelector(SayingYesTo("leaflet")).SelectToDrop("drop the paper", context);

        names.Should().ContainSingle().Which.Should().Match(n => Repository.GetItemInInventory(n, context) == leaflet);
    }

    [Test]
    public async Task Should_NotAskJev_When_NothingCanBeChosen()
    {
        var jev = SayingYesTo();

        var names = await new TakeDropSelector(jev).SelectToDrop("drop everything", InKitchen());

        names.Should().BeEmpty();
        jev.Requests.Should().Be(0);
    }

    /// <summary>
    ///     The player in the kitchen holding the lamp, having just taken the sack and then the bottle: the run of
    ///     takes that "them" refers to, as the take path records it.
    /// </summary>
    private static ZorkIContext HoldingLampAfterTakingSackThenBottle()
    {
        var context = InKitchen();
        var kitchen = (ICanContainItems)context.CurrentLocation;
        context.ItemPlacedHere(Repository.GetItem<Lantern>());
        foreach (var item in new IItem[] { Repository.GetItem<BrownSack>(), Repository.GetItem<Bottle>() })
        {
            kitchen.RemoveItem(item);
            context.ItemPlacedHere(item);
            context.RememberAntecedentNoun(item.NounsForMatching[0]);
        }

        context.LastInput = "take bottle";
        context.LastResponse = "Taken.";
        return context;
    }

    private static async Task<List<string>> QuestionsFor(string command, IContext context, bool drop = true)
    {
        var questions = new List<string>();
        var jev = new FakeJev((_, q) =>
        {
            questions.Add(q.Instructions);
            return new JevAnswer("noul", 0.1, null, null, null, "{}");
        });

        var selector = new TakeDropSelector(jev);
        await (drop ? selector.SelectToDrop(command, context) : selector.SelectToTake(command, context));
        return questions;
    }

    [Test]
    public async Task Should_TellJevWhatThemMeans_When_TheCommandSaysThem()
    {
        // Issue #626: "take sack. take bottle. drop them" with a lamp in hand. Told only "drop them" and what the
        // player holds, Jev reads "them" as everything held, and the lamp goes too. "them" is the run of takes.
        var questions = await QuestionsFor("drop them", HoldingLampAfterTakingSackThenBottle());

        questions.Should().HaveCount(3).And
            .AllSatisfy(q => q.Should().Contain("\"them\" means the brown sack and the bottle"));
    }

    [Test]
    public async Task Should_TellJevWhatItMeans_When_TheCommandSaysIt()
    {
        var questions = await QuestionsFor("drop it", HoldingLampAfterTakingSackThenBottle());

        questions.Should().AllSatisfy(q => q.Should().Contain("\"it\" means the bottle"));
    }

    [Test]
    public async Task Should_TellJevWhatThemMeans_When_Taking()
    {
        // The same run, the other way round: dropped the sack and the bottle, then "take them".
        var context = InKitchen();
        context.RememberAntecedentNoun("sack");
        context.RememberAntecedentNoun("bottle");

        var questions = await QuestionsFor("pick them up", context, drop: false);

        questions.Should().NotBeEmpty().And
            .AllSatisfy(q => q.Should().Contain("\"them\" means the brown sack and the bottle"));
    }

    [TestCase("take everything that is on the table")]
    [TestCase("take that bottle and the sack")]
    [TestCase("take those things")]
    public async Task Should_SayNothingAboutPronouns_When_TheWordIsADeterminerOrStartsAClause(string command)
    {
        // The pronoun resolver leaves "that" in "everything that is" or "that bottle" as typed, so these are the
        // commands that reach the selector with the word still in them. Telling Jev the word means the lamp the
        // player just dropped would make it pick the lamp.
        var context = InKitchen();
        var lamp = Repository.GetItem<Lantern>();
        ((ICanContainItems)context.CurrentLocation).ItemPlacedHere(lamp);
        context.RememberAntecedentNoun(lamp.NounsForMatching[0]);

        var questions = await QuestionsFor(command, context, drop: false);

        questions.Should().NotBeEmpty().And.AllSatisfy(q => q.Should().NotContain(" means "));
    }

    [Test]
    public async Task Should_TellJevItMeansTheObjectLastHandled_When_AnotherObjectSharesItsNoun()
    {
        // The ID card is remembered by its first noun, "card", which the kitchen access card also answers to. "it" is
        // the ID card, the object whose own name that is, not whichever card comes first.
        var context = InKitchen();
        context.ItemPlacedHere(Repository.GetItem<Planetfall.Item.Kalamontee.Admin.KitchenAccessCard>());
        var idCard = Repository.GetItem<Planetfall.Item.Feinstein.IdCard>();
        context.ItemPlacedHere(idCard);
        context.RememberAntecedentNoun(idCard.NounsForMatching[0]);

        var questions = await QuestionsFor("drop it", context);

        questions.Should().NotBeEmpty().And.AllSatisfy(q => q.Should().Contain("\"it\" means the card,"));
    }

    [Test]
    public async Task Should_DropTheRunOfTakes_When_ThePlayerSaysDropThem()
    {
        // Issue #626, through the processor: Jev picks the sack and the bottle; both go, the lamp stays.
        var context = HoldingLampAfterTakingSackThenBottle();
        var processor = new TakeOrDropInteractionProcessor(_gpt.Object,
            new TakeDropSelector(SayingYesTo("brown sack (", "the bottle (")));

        var (_, message) = await processor.Process(new DropIntent { OriginalInput = "drop them", Noun = "them" },
            context, Mock.Of<IGenerationClient>());

        context.Items.Should().ContainSingle().Which.Should().BeOfType<Lantern>();
        message.Should().NotContainEquivalentOf("carrying");
        _gpt.VerifyNoOtherCalls();
    }

    [Test]
    public async Task Should_SayNothingAboutPronouns_When_TheCommandHasNone()
    {
        var questions = await QuestionsFor("drop the lamp", HoldingLampAfterTakingSackThenBottle());

        questions.Should().NotBeEmpty().And.AllSatisfy(q => q.Should().NotContain(" means "));
    }

    [Test]
    public async Task Should_SayNothingAboutThem_When_NothingItCouldMeanIsHere()
    {
        // "them" was the lunch and garlic, which are not here: telling Jev it means nothing it can see would only
        // mislead it, so the question is asked as before.
        var context = HoldingLampAfterTakingSackThenBottle();
        context.LastNouns = ["lunch", "garlic"];

        var questions = await QuestionsFor("drop them", context);

        questions.Should().NotBeEmpty().And.AllSatisfy(q => q.Should().NotContain(" means "));
    }

    [Test]
    public async Task Should_AskOnceOnThePinnedModel()
    {
        var jev = SayingYesTo("brown sack");

        await new TakeDropSelector(jev).SelectToTake("take the sack", InKitchen());

        jev.Requests.Should().Be(1);
        jev.Models.Should().Equal(TakeDropSelector.Model);
    }

    [Test]
    public async Task Should_ReturnNull_When_JevGivesNoAnswer()
    {
        (await new TakeDropSelector(NoAnswer()).SelectToTake("take the sack", InKitchen())).Should().BeNull();
    }

    [Test]
    public async Task Should_TakeWhatJevChose_WithoutAskingGpt()
    {
        var context = InKitchen();
        var processor = new TakeOrDropInteractionProcessor(_gpt.Object,
            new TakeDropSelector(SayingYesTo("brown sack", "glass bottle")));

        await processor.Process(new TakeIntent { OriginalInput = "take everything", Noun = "everything" }, context,
            Mock.Of<IGenerationClient>());

        context.Items.Should().Contain(Repository.GetItem<BrownSack>()).And.Contain(Repository.GetItem<Bottle>());
        _gpt.VerifyNoOtherCalls();
    }

    [Test]
    public async Task Should_FallBackToGpt_When_JevGivesNoAnswer()
    {
        var context = InKitchen();
        _gpt.Setup(p => p.GetListOfItemsToTake("take the sack", It.IsAny<string>())).ReturnsAsync(["brown sack"]);
        var processor = new TakeOrDropInteractionProcessor(_gpt.Object, new TakeDropSelector(NoAnswer()));

        await processor.Process(new TakeIntent { OriginalInput = "take the sack", Noun = "sack" }, context,
            Mock.Of<IGenerationClient>());

        context.Items.Should().Contain(Repository.GetItem<BrownSack>());
        _gpt.Verify(p => p.GetListOfItemsToTake("take the sack", It.IsAny<string>()), Times.Once);
    }

    [Test]
    public async Task Should_DropWhatJevChose_WithoutAskingGpt()
    {
        var context = InKitchen();
        var leaflet = Repository.GetItem<Leaflet>();
        var sword = Repository.GetItem<Sword>();
        context.ItemPlacedHere(leaflet);
        context.ItemPlacedHere(sword);
        var processor = new TakeOrDropInteractionProcessor(_gpt.Object, new TakeDropSelector(SayingYesTo("leaflet")));

        await processor.Process(new DropIntent { OriginalInput = "drop the leaflet", Noun = "leaflet" }, context,
            Mock.Of<IGenerationClient>());

        context.Items.Should().NotContain(leaflet).And.Contain(sword);
        _gpt.VerifyNoOtherCalls();
    }
}
