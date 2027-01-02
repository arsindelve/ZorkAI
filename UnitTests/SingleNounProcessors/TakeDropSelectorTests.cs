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

    /// <summary>Says yes (0.9) when the object asked about mentions one of <paramref name="yes" />, no (0.1) otherwise.</summary>
    private static FakeJev SayingYesTo(params string[] yes) =>
        new((_, q) => new JevAnswer("noul", yes.Any(ObjectAskedAbout(q).Contains) ? 0.9 : 0.1, null, null, null, "{}"));

    /// <summary>The question itself, without the facts that follow it.</summary>
    private static string ObjectAskedAbout(JevQuestion question) => question.Instructions.Split('?')[0];

    private static bool IsAboutAnObjectInReach(string question) =>
        question.Contains("ask to") && !question.Contains("the lower card?");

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
            if (IsAboutAnObjectInReach(q.Instructions))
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
            if (IsAboutAnObjectInReach(q.Instructions))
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
    public async Task Should_ReturnTheObjects_When_JevChoosesThem()
    {
        var context = InKitchen();

        var chosen = await new TakeDropSelector(SayingYesTo("brown sack", "glass bottle")).SelectToTake("take all", context);

        chosen!.Items.Should().BeEquivalentTo(new IItem[] { Repository.GetItem<BrownSack>(), Repository.GetItem<Bottle>() });
    }

    [TestCase(0.49, false)]
    [TestCase(0.5, true)]
    public async Task Should_ChooseAnObject_When_JevIsAtLeastHalfSure(double p, bool chosen)
    {
        var jev = new FakeJev((_, q) =>
            new JevAnswer("noul", q.Instructions.Contains("brown sack") ? p : 0.0, null, null, null, "{}"));

        var names = await new TakeDropSelector(jev).SelectToTake("take the sack", InKitchen());

        names!.Items.Should().HaveCount(chosen ? 1 : 0);
    }

    [Test]
    public async Task Should_AskAboutWhatThePlayerHolds_When_Dropping()
    {
        var context = InKitchen();
        var leaflet = Repository.GetItem<Leaflet>();
        context.ItemPlacedHere(leaflet);
        context.ItemPlacedHere(Repository.GetItem<Sword>());

        var chosen = await new TakeDropSelector(SayingYesTo("leaflet")).SelectToDrop("drop the paper", context);

        chosen!.Items.Should().ContainSingle().Which.Should().BeSameAs(leaflet);
    }

    [Test]
    public async Task Should_NotAskJev_When_NothingCanBeChosen()
    {
        var jev = SayingYesTo();

        var names = await new TakeDropSelector(jev).SelectToDrop("drop everything", InKitchen());

        names!.Items.Should().BeEmpty();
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
        }

        context.LastInput = "take bottle";
        context.LastResponse = "Taken.";
        return context;
    }

    private static async Task<List<string>> QuestionsFor(string command, IContext context, bool drop = true,
        PronounMeanings? pronouns = null)
    {
        var questions = new List<string>();
        var jev = new FakeJev((_, q) =>
        {
            if (IsAboutAnObjectInReach(q.Instructions))
                questions.Add(q.Instructions);
            return new JevAnswer("noul", 0.1, null, null, null, "{}");
        });

        var selector = new TakeDropSelector(jev);
        await (drop ? selector.SelectToDrop(command, context, pronouns) : selector.SelectToTake(command, context, pronouns));
        return questions;
    }

    private static PronounMeanings Meaning(string command, string word, params IItem[] items) =>
        new(command, new Dictionary<string, IReadOnlyList<IItem>> { [word] = items });

    [Test]
    public async Task Should_TellJevWhoseNameAWordIs_When_AnotherObjectOnlyHasItInALongerName()
    {
        // "take gold", with the pot of gold beside the solid-gold coffin. "gold" is the pot's name; the coffin has it
        // only inside "gold coffin". Not told so, Jev put the coffin at 0.37 to 0.46 against a yes at 0.5, and now
        // and then the game asked "Do you mean the solid-gold coffin or the pot of gold?".
        var context = InKitchen();
        var kitchen = (ICanContainItems)context.CurrentLocation;
        kitchen.ItemPlacedHere(Repository.GetItem<Coffin>());
        kitchen.ItemPlacedHere(Repository.GetItem<PotOfGold>());

        var questions = await QuestionsFor("take gold", context, drop: false);

        const string told = "\"gold\" is a name of the pot here, and only part of a name of this object.";
        questions.Should().ContainSingle(q => q.Contains(told)).Which.Should().Contain("the coffin");
    }

    [Test]
    public async Task Should_NotSayWhoseNameAWordIs_When_ItIsNoPartOfThisObjectsNames()
    {
        // "take gold" says nothing new about the bottle, and "take lantern" nothing about either lantern.
        var context = InKitchen();
        var kitchen = (ICanContainItems)context.CurrentLocation;
        kitchen.ItemPlacedHere(Repository.GetItem<PotOfGold>());
        kitchen.ItemPlacedHere(Repository.GetItem<Lantern>());
        kitchen.ItemPlacedHere(Repository.GetItem<BurnedOutLantern>());

        (await QuestionsFor("take gold", context, drop: false)).Should().NotContain(q => q.Contains("is a name of"));
        (await QuestionsFor("take lantern", context, drop: false)).Should().NotContain(q => q.Contains("is a name of"));
    }

    [Test]
    public async Task Should_TellJevWhichOfTwoCardsItMeans_When_TheyShareANoun()
    {
        var context = InKitchen();
        var idCard = Repository.GetItem<Planetfall.Item.Feinstein.IdCard>();
        context.ItemPlacedHere(Repository.GetItem<Planetfall.Item.Kalamontee.Admin.KitchenAccessCard>());
        context.ItemPlacedHere(idCard);

        var questions = await QuestionsFor("drop card", context, pronouns: Meaning("drop it", "it", idCard));

        questions.Should().HaveCount(2);
        questions.Should().ContainSingle(q => q.Contains("\"it\" means this object.")).Which.Should().Contain("id card");
        questions.Should().ContainSingle(q => q.Contains("\"it\" does not mean this object.")).Which.Should()
            .Contain("kitchen access card");
    }

    [TestCase("drop the sack with everything in it")]
    [TestCase("drop the lamp")]
    public async Task Should_SayNothingAboutPronouns_When_NoneStandsForAnything(string command)
    {
        var questions = await QuestionsFor(command, HoldingLampAfterTakingSackThenBottle());

        questions.Should().NotBeEmpty().And.AllSatisfy(q => q.Should().NotContain("In this command"));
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

    private Task Take(string command, string noun, IContext context, FakeJev jev) =>
        new TakeOrDropInteractionProcessor(_gpt.Object, new TakeDropSelector(jev)).Process(
            new TakeIntent { OriginalInput = command, Noun = noun }, context, Mock.Of<IGenerationClient>());

    private Task Drop(string command, string noun, IContext context, FakeJev jev) =>
        new TakeOrDropInteractionProcessor(_gpt.Object, new TakeDropSelector(jev)).Process(
            new DropIntent { OriginalInput = command, Noun = noun }, context, Mock.Of<IGenerationClient>());

    [Test]
    public async Task Should_TakeNothing_When_TheExclusionsLeaveNothing()
    {
        // The intent parser can hand over the *excluded* noun. Looking it up because nothing was chosen took the very
        // object the player left out.
        var context = InKitchen();

        await Take("take all but the sack and the bottle", "sack", context, SayingYesTo());

        context.Items.Should().BeEmpty();
    }

    [Test]
    public async Task Should_DropNothing_When_TheExclusionsLeaveNothing()
    {
        var context = InKitchen();
        context.ItemPlacedHere(Repository.GetItem<Sword>());

        await Drop("drop everything except the sword", "sword", context, SayingYesTo());

        context.Items.Should().ContainSingle().Which.Should().BeOfType<Sword>();
    }

    [Test]
    public async Task Should_StillSayItIsDark_When_TakingAllButSomethingInTheDark()
    {
        var context = new ZorkIContext { CurrentLocation = Repository.GetLocation<Attic>() };
        var processor = new TakeOrDropInteractionProcessor(_gpt.Object, new TakeDropSelector(SayingYesTo()));

        var (_, message) = await processor.Process(
            new TakeIntent { OriginalInput = "take all but the rope", Noun = "rope" }, context,
            Mock.Of<IGenerationClient>());

        message.Should().Contain("too dark");
    }

    private static Planetfall.PlanetfallContext InPlanetfall() =>
        new() { CurrentLocation = Repository.GetLocation<Planetfall.Location.Kalamontee.StorageWest>() };

    [TestCase("take the id card", true)]
    [TestCase("take lower card", false)]
    [TestCase("take all", false)]
    public async Task Should_OfferWhatIsInAHeldContainer_When_TheCommandNamesIt(string command, bool offered)
    {
        // Issue #536: "lower card" names another card, so it must not bring up the ID card by its bare "card".
        var context = InPlanetfall();
        var uniform = Repository.GetItem<Planetfall.Item.Feinstein.PatrolUniform>();
        context.ItemPlacedHere(uniform);
        uniform.ItemPlacedHere(Repository.GetItem<Planetfall.Item.Feinstein.IdCard>());

        var questions = await QuestionsFor(command, context, drop: false);

        questions.Any(q => q.Split('?')[0].Contains("id card")).Should().Be(offered);
    }

    [TestCase("drop lower card", true)]
    [TestCase("drop the card", false)]
    [TestCase("drop the id card", false)]
    public async Task Should_TellJevAboutAnotherObject_When_TheCommandNamesOneThatIsNotHeld(string command, bool told)
    {
        // Issue #536: told only of the ID card, Jev (live) takes it for the "lower card" the player isn't holding.
        var context = InPlanetfall();
        context.ItemPlacedHere(Repository.GetItem<Planetfall.Item.Feinstein.IdCard>());

        var questions = await QuestionsFor(command, context);

        questions.Should().ContainSingle().Which
            .Contains("The game also has a \"lower card\", which is not one of these.").Should().Be(told);
    }

    [Test]
    public async Task Should_DropTheGroup_When_ThePlayerNamesItWithOneWord()
    {
        // "weapons" is no object's own noun. It was looked up as one, found nothing, and Jev's right answer was lost.
        var context = InKitchen();
        context.ItemPlacedHere(Repository.GetItem<Sword>());
        context.ItemPlacedHere(Repository.GetItem<NastyKnife>());
        context.ItemPlacedHere(Repository.GetItem<Lantern>());

        await Drop("drop the weapons", "weapons", context, SayingYesTo("sword", "knife"));

        context.Items.Should().ContainSingle().Which.Should().BeOfType<Lantern>();
    }

    [Test]
    public async Task Should_DropTheOnlyOneOfTheGroup_When_ThePlayerNamesTheGroup()
    {
        var context = InKitchen();
        context.ItemPlacedHere(Repository.GetItem<Sword>());
        context.ItemPlacedHere(Repository.GetItem<Lantern>());

        await Drop("drop the weapons", "weapons", context, SayingYesTo("sword"));

        context.Items.Should().ContainSingle().Which.Should().BeOfType<Lantern>();
    }

    [Test]
    public async Task Should_TakeTheGroup_When_ThePlayerNamesItWithOneWord()
    {
        var context = InKitchen();

        await Take("take the containers", "containers", context, SayingYesTo("brown sack", "glass bottle"));

        context.Items.Should().HaveCount(2);
    }

    [Test]
    public async Task Should_AskOnceOnThePinnedModel_When_Choosing()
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
    public async Task Should_NotAskGpt_When_JevChoosesWhatToTake()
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

    /// <summary>What the GPT parser was shown for the command, when Jev has no answer.</summary>
    private async Task<string> ShownToGpt(IContext context, IntentBase intent)
    {
        var shown = "";
        _gpt.Setup(p => p.GetListOfItemsToTake(It.IsAny<string>(), It.IsAny<string>()))
            .Callback((string _, string listing) => shown = listing).ReturnsAsync([]);
        _gpt.Setup(p => p.GetListOfItemsToDrop(It.IsAny<string>(), It.IsAny<string>()))
            .Callback((string _, string listing) => shown = listing).ReturnsAsync([]);
        var processor = new TakeOrDropInteractionProcessor(_gpt.Object, new TakeDropSelector(NoAnswer()));

        if (intent is TakeIntent take)
            await processor.Process(take, context, Mock.Of<IGenerationClient>());
        else
            await processor.Process((DropIntent)intent, context, Mock.Of<IGenerationClient>());
        return shown;
    }

    [Test]
    public async Task Should_ShowGptTheObjectsThePlayerCouldTake_NotTheRoomsProse()
    {
        // Shown the room description, GPT took "everything but the sword" to include the rug and the trophy case,
        // which the prose mentions and nobody can pick up.
        var context = new ZorkIContext { CurrentLocation = Repository.GetLocation<LivingRoom>() };

        var shown = await ShownToGpt(context,
            new TakeIntent { OriginalInput = "take everything but the sword", Noun = "everything" });

        shown.Split('\n').Select(line => line.Trim()).Should().BeEquivalentTo(
            "brass lantern (also called lantern, lamp, light)",
            "sword (also called glamdring, orcrist, elvish)");
    }

    [Test]
    public async Task Should_ShowGptWhatThePlayerHolds_AndWhatItMeans_When_Dropping()
    {
        var context = InKitchen();
        var bottle = Repository.GetItem<Bottle>();
        var sack = Repository.GetItem<BrownSack>();
        context.ItemPlacedHere(sack);
        context.ItemPlacedHere(bottle);
        var pronouns = new PronounMeanings("drop it",
            new Dictionary<string, IReadOnlyList<IItem>> { ["it"] = [bottle] });

        var shown = await ShownToGpt(context,
            new DropIntent { OriginalInput = "drop bottle", Noun = "bottle", Pronouns = pronouns });

        shown.Split('\n').Select(line => line.Trim()).Should().BeEquivalentTo(
            "brown sack (also called sack, bag, elongated brown sack). In this command, \"it\" does not mean this object.",
            "bottle (also called glass bottle). In this command, \"it\" means this object.");
        _gpt.Verify(p => p.GetListOfItemsToDrop("drop it", It.IsAny<string>()), Times.Once);
    }

    [Test]
    public async Task Should_TellGptWhatTheCommandNamesThatIsNotInTheList()
    {
        // "manual" is the owner's manual, which is not in hand. Shown only the leaflet, GPT takes it for that.
        var context = InKitchen();
        context.ItemPlacedHere(Repository.GetItem<Leaflet>());
        Repository.GetItem<Manual>();

        var shown = await ShownToGpt(context, new DropIntent { OriginalInput = "drop the manual", Noun = "manual" });

        shown.Split('\n').Select(line => line.Trim()).Should().BeEquivalentTo(
            "leaflet (also called mail, booklet, pamphlet, advertisement)",
            "The game also has a \"manual\", which is not one of these.");
    }

    [Test]
    public async Task Should_NotMatchAnEchoedNameLoosely_When_GptGivesThePlayersWordBack()
    {
        // Issue #536, as GPT answers it now: "lower card" back, because nothing in the list is one. Looked up the old
        // way, that found the ID card by its "card".
        var context = InKitchen();
        var idCard = Repository.GetItem<Planetfall.Item.Feinstein.IdCard>();
        context.ItemPlacedHere(idCard);
        _gpt.Setup(p => p.GetListOfItemsToDrop(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(["lower card"]);
        var processor = new TakeOrDropInteractionProcessor(_gpt.Object, new TakeDropSelector(NoAnswer()));

        var (_, reply) = await processor.Process(new DropIntent { OriginalInput = "drop lower card", Noun = "lower card" },
            context, Mock.Of<IGenerationClient>());

        context.Items.Should().Contain(idCard);
        reply.Should().Be("You don't have that!");
    }

    [Test]
    public async Task Should_KnowAnObjectByItsOwnWords_When_GptDoesNotUseTheListsName()
    {
        var context = new ZorkIContext { CurrentLocation = Repository.GetLocation<LivingRoom>() };
        _gpt.Setup(p => p.GetListOfItemsToTake(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(["elvish sword"]);
        var processor = new TakeOrDropInteractionProcessor(_gpt.Object, new TakeDropSelector(NoAnswer()));

        await processor.Process(new TakeIntent { OriginalInput = "take the sword", Noun = "sword" }, context,
            Mock.Of<IGenerationClient>());

        context.Items.Should().Equal(Repository.GetItem<Sword>());
    }

    [Test]
    public async Task Should_TakeTheObjectGptNamesFromTheList()
    {
        // Both lanterns answer to "lantern"; the list names each by a name of its own.
        var context = new ZorkIContext { CurrentLocation = Repository.GetLocation<LivingRoom>() };
        var burnedOut = Repository.GetItem<BurnedOutLantern>();
        ((ICanContainItems)context.CurrentLocation).ItemPlacedHere(burnedOut);
        _gpt.Setup(p => p.GetListOfItemsToTake("take the dead lantern", It.IsAny<string>()))
            .ReturnsAsync(["burned-out lantern"]);
        var processor = new TakeOrDropInteractionProcessor(_gpt.Object, new TakeDropSelector(NoAnswer()));

        await processor.Process(new TakeIntent { OriginalInput = "take the dead lantern", Noun = "lantern" }, context,
            Mock.Of<IGenerationClient>());

        context.Items.Should().Equal(burnedOut);
    }

    [Test]
    public async Task Should_NotAskGpt_When_JevChoosesWhatToDrop()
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
