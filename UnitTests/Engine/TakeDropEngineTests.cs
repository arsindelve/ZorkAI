using ChatLambda;
using CloudWatch;
using CloudWatch.Model;
using GameEngine;
using GameEngine.Item;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.AIParsing;
using Model.Intent;
using Model.Interface;
using Model.Item;
using Model.Location;
using Planetfall;
using Planetfall.Item.Feinstein;
using Planetfall.Item.Kalamontee.Admin;
using Planetfall.Item.Kalamontee.Mech.FloydPart;
using Planetfall.Location.Kalamontee;
using UnitTests.Pronouns;
using ZorkOne;
using Kitchen = ZorkOne.Location.Kitchen;

namespace UnitTests.Engine;

/// <summary>
///     Take and drop through the whole engine with Jev choosing (PR #624): what the engine tells Jev, and what the
///     game then does with the answer. <see cref="LiteralJev" /> knows only what the engine tells it.
/// </summary>
public class TakeDropEngineTests
{
    private readonly Mock<IGenerationClient> _narrator = new();

    [SetUp]
    public void SetUp()
    {
        _narrator.Setup(c => c.GenerateNarration(It.IsAny<Request>(), It.IsAny<string>()))
            .ReturnsAsync("NARRATOR");
    }

    [TearDown]
    public void TearDown() => Repository.Reset();

    private GameEngine<TGame, TContext> Playing<TGame, TContext, TRoom>(LiteralJev jev)
        where TGame : class, IInfocomGame, new()
        where TContext : Context<TGame>, new()
        where TRoom : class, ILocation, new()
    {
        Repository.Reset();
        var engine = new GameEngine<TGame, TContext>(new ItemProcessorFactory(Mock.Of<IAITakeAndAndDropParser>()),
            new TakeDropParser(), _narrator.Object, Mock.Of<ISecretsManager>(), Mock.Of<ICloudWatchLogger<TurnLog>>(),
            Mock.Of<IParseConversation>(), jev);
        engine.Context.CurrentLocation = Repository.GetLocation<TRoom>();
        return engine;
    }

    private GameEngine<ZorkI, ZorkIContext> Zork<TRoom>(LiteralJev jev) where TRoom : class, ILocation, new() =>
        Playing<ZorkI, ZorkIContext, TRoom>(jev);

    private GameEngine<PlanetfallGame, PlanetfallContext> PlanetfallIn<TRoom>(LiteralJev jev)
        where TRoom : class, ILocation, new() => Playing<PlanetfallGame, PlanetfallContext, TRoom>(jev);

    private static T Held<T>(IContext context) where T : IItem, new()
    {
        var item = Repository.GetItem<T>();
        item.CurrentLocation?.RemoveItem(item);
        context.ItemPlacedHere(item);
        return item;
    }

    /// <summary>As the live parser does: "take ..." and "drop ..." with the first noun, anything else is nothing.</summary>
    private sealed class TakeDropParser() : TestParser(new ZorkOne.GlobalCommand.ZorkOneGlobalCommandFactory())
    {
        public override Task<IntentBase> DetermineComplexIntentType(string? input, string locationDescription,
            string sessionId)
        {
            var noun = input!.Split(' ').Skip(1).FirstOrDefault(w => w != "the");
            return Task.FromResult<IntentBase>(input.Split(' ')[0] switch
            {
                "take" => new TakeIntent { OriginalInput = input, Noun = noun },
                "drop" => new DropIntent { OriginalInput = input, Noun = noun },
                _ => new NullIntent()
            });
        }
    }

    [Test]
    public async Task Should_TakeTheCardFloydHolds_When_AnotherCardIsInAPocket()
    {
        var game = PlanetfallIn<ElevatorLobby>(new LiteralJev());
        var uniform = Held<PatrolUniform>(game.Context);
        var idCard = Repository.GetItem<IdCard>();
        uniform.ItemPlacedHere(idCard);
        var floyd = Repository.GetItem<Floyd>();
        ((ICanContainItems)game.Context.CurrentLocation).ItemPlacedHere(floyd);
        var floydsCard = Repository.GetItem<LowerElevatorAccessCard>();
        floyd.ItemBeingHeld = floydsCard;
        floydsCard.CurrentLocation = floyd;

        await game.GetResponse("take card");

        game.Context.Items.Should().Contain(floydsCard).And.NotContain(idCard);
    }

    [Test]
    public async Task Should_NotTellJevTheCurrentCommandIsThePreviousOne_When_Taking()
    {
        var jev = new LiteralJev();
        var game = Zork<Kitchen>(jev);

        await game.GetResponse("take bottle");
        await game.GetResponse("take sack");

        jev.States.Should().HaveCount(2).And.NotContain(s => s.Contains("\"previous_command\":\"take sack\""));
    }

    [Test]
    public async Task Should_DropOnlyTheObjectItMeans_When_AnotherSharesItsNoun()
    {
        var game = PlanetfallIn<ElevatorLobby>(new LiteralJev(FakeJev.Answering("id_card", 0.95, gameThing: 0.95)));
        var idCard = Held<IdCard>(game.Context);
        var kitchenCard = Held<KitchenAccessCard>(game.Context);

        await game.GetResponse("drop it");

        game.Context.Items.Should().Contain(kitchenCard).And.NotContain(idCard);
    }

    [Test]
    public async Task Should_KeepTheIdCard_When_TheCardNamedHasNotBeenLoadedYet()
    {
        var game = PlanetfallIn<ElevatorLobby>(new LiteralJev());
        var idCard = Held<IdCard>(game.Context);
        Repository.GetAllItems().Should().NotContain(i => i is KitchenAccessCard, "the case is that it isn't loaded");

        var response = await game.GetResponse("drop the kitchen card");

        game.Context.Items.Should().Contain(idCard);
        response.Should().Contain("don't have that");
    }

    [Test]
    public async Task Should_SayNothingAboutIt_When_TheResolverLeftItAsTyped()
    {
        var jev = new LiteralJev(FakeJev.Answering("not_a_reference", 0.95, gameThing: 0.05));
        var game = Zork<Kitchen>(jev);
        var lamp = Held<Lantern>(game.Context);
        var sack = Held<BrownSack>(game.Context);
        game.Context.RememberAntecedentNoun(lamp.NounsForMatching[0]);

        await game.GetResponse("drop the sack with everything in it");

        jev.Questions.Should().NotBeEmpty().And.NotContain(q => q.Contains("\"it\" means"));
        game.Context.Items.Should().Contain(lamp).And.NotContain(sack);
    }

    [Test]
    public async Task Should_KeepTheRest_When_ThemIsOneObjectTheResolverWouldNotRewrite()
    {
        // "take sack. take bottle. examine sack. drop them": Jev says the sack, which is singular, so the word stays.
        var game = Zork<Kitchen>(new LiteralJev(FakeJev.Answering("sack", 0.95, gameThing: 0.95,
            sets: new Dictionary<string, double> { ["sack"] = 0.9 })));
        var lamp = Held<Lantern>(game.Context);
        var sack = Held<BrownSack>(game.Context);

        await game.GetResponse("drop them");

        game.Context.Items.Should().Contain(lamp).And.NotContain(sack);
    }

    [TestCase("take the lunch and the garlic", new[] { typeof(Lunch), typeof(Garlic) })]
    [TestCase("take the bottle and the lunch", new[] { typeof(Bottle), typeof(Lunch) })]
    public async Task Should_TakeEverythingNamed_When_SomeOfItIsInAHeldContainer(string command, Type[] taken)
    {
        var game = Zork<Kitchen>(new LiteralJev());
        Held<BrownSack>(game.Context).IsOpen = true;

        await game.GetResponse(command);

        game.Context.Items.Select(i => i.GetType()).Should().BeEquivalentTo(taken.Append(typeof(BrownSack)));
    }

    [Test]
    public async Task Should_SayWhatIsMissing_When_TakingTwoThingsAndOneIsNotHere()
    {
        var game = Zork<LivingRoom>(new LiteralJev());

        var response = await game.GetResponse("take the sword and the rope");

        game.Context.HasItem<Sword>().Should().BeTrue();
        response.Should().Contain("sword: Taken").And.Contain("rope: NARRATOR");
    }

    [Test]
    public async Task Should_SayWhatIsMissing_When_DroppingTwoThingsAndOneIsNotHeld()
    {
        var game = Zork<LivingRoom>(new LiteralJev());
        Held<Sword>(game.Context);

        var response = await game.GetResponse("drop the sword and the rope");

        game.Context.HasItem<Sword>().Should().BeFalse();
        response.Should().Contain("sword: Dropped").And.Contain("rope: NARRATOR");
    }

    [Test]
    public async Task Should_NotMentionTheExcludedObject_When_ItIsNotHere()
    {
        var game = Zork<Kitchen>(new LiteralJev());

        var response = await game.GetResponse("take the sack and the bottle but not the rope");

        game.Context.Items.Should().HaveCount(2);
        response.Should().NotContain("rope");
    }

    [TestCase("take the door")]
    [TestCase("take the red door and the blue door")]
    public async Task Should_AnswerSomething_When_EverythingNamedIsFixed(string command)
    {
        var game = PlanetfallIn<ElevatorLobby>(new LiteralJev());

        var response = await game.GetResponse(command);

        response.Should().NotBeNullOrWhiteSpace();
        game.Context.Items.Should().NotContain(i => i is ElevatorLandingDoor);
    }

    private static TrophyCase CaseHoldingTwoTreasures(IContext context)
    {
        var trophyCase = Repository.GetItem<TrophyCase>();
        foreach (var treasure in new IItem[] { Repository.GetItem<Egg>(), Repository.GetItem<Painting>() })
        {
            treasure.CurrentLocation?.RemoveItem(treasure);
            trophyCase.ItemPlacedHere(treasure);
            trophyCase.OnItemPlacedHere(treasure, context);
        }

        return trophyCase;
    }

    [TestCase("take the egg and the painting")]
    [TestCase("take all")]
    public async Task Should_TakeBackThePoints_When_TreasuresLeaveTheTrophyCaseTogether(string command)
    {
        var game = Zork<LivingRoom>(new LiteralJev());
        var before = game.Context.Score;
        CaseHoldingTwoTreasures(game.Context).IsOpen = true;
        game.Context.Score.Should().BeGreaterThan(before);

        await game.GetResponse(command);

        game.Context.HasItem<Egg>().Should().BeTrue();
        game.Context.HasItem<Painting>().Should().BeTrue();
        Repository.GetItem<TrophyCase>().Items.Should().BeEmpty();
        game.Context.Score.Should().Be(before + ScoreForFirstPickingUp(game.Context));
    }

    /// <summary>Picking a treasure up for the first time scores too; only the points for the case must come off.</summary>
    private static int ScoreForFirstPickingUp(IContext context) =>
        context.Items.OfType<IGivePointsWhenFirstPickedUp>().Sum(i => i.NumberOfPoints);

    [TestCase("take the coal and the trident")]
    [TestCase("take all")]
    public async Task Should_LeaveWhatIsTooHeavy_When_TakingSeveralThings(string command)
    {
        var game = Zork<Kitchen>(new LiteralJev());
        foreach (var item in new IItem[] { Repository.GetItem<Coal>(), Repository.GetItem<Trident>() })
        {
            item.CurrentLocation?.RemoveItem(item);
            ((ICanContainItems)game.Context.CurrentLocation).ItemPlacedHere(item);
        }

        // Together just under the limit, so there is strength left for one more thing, not for two.
        Held<Coffin>(game.Context);
        Held<AirPump>(game.Context);

        var response = await game.GetResponse(command);

        response.Should().Contain("Your load is too heavy");
        game.Context.Items.Where(i => i is Coal or Trident).Should().HaveCountLessThan(2);
    }

    [TestCase("take the egg and the painting")]
    [TestCase("take all")]
    public async Task Should_LeaveTheTreasures_When_TheTrophyCaseIsClosed(string command)
    {
        var game = Zork<LivingRoom>(new LiteralJev());
        CaseHoldingTwoTreasures(game.Context).IsOpen = false;

        await game.GetResponse(command);

        Repository.GetItem<TrophyCase>().Items.Should().HaveCount(2);
    }

    [TestCase("take the access card", false)]
    [TestCase("drop the access card", true)]
    public async Task Should_AskWhichOne_When_OneNounFitsTwoObjects(string command, bool held)
    {
        var game = PlanetfallIn<ElevatorLobby>(new LiteralJev());
        var kitchen = Held<KitchenAccessCard>(game.Context);
        var upper = Held<UpperElevatorAccessCard>(game.Context);
        var room = (ICanContainItems)game.Context.CurrentLocation;
        if (!held)
            foreach (var card in new IItem[] { kitchen, upper })
            {
                game.Context.RemoveItem(card);
                room.ItemPlacedHere(card);
            }

        var question = await game.GetResponse(command);

        question.Should().Contain("Do you mean").And.Contain("kitchen access card")
            .And.Contain("upper elevator access card");
        game.Context.Items.Contains(kitchen).Should().Be(held);
        game.Context.Items.Contains(upper).Should().Be(held);

        await game.GetResponse("the kitchen card");

        game.Context.Items.Contains(kitchen).Should().Be(!held);
        game.Context.Items.Contains(upper).Should().Be(held);
    }

    [Test]
    public async Task Should_SayYouHaveIt_When_TakingSomethingAlreadyHeld()
    {
        var game = Zork<Kitchen>(new LiteralJev());
        Held<Sword>(game.Context);

        (await game.GetResponse("take the sword")).Should().Contain("You already have that!");
    }

    [Test]
    public async Task Should_SayItIsDark_When_TakingSomethingInTheDark()
    {
        var game = Zork<Attic>(new LiteralJev());

        (await game.GetResponse("take the rope")).Should().Contain("too dark");
        game.Context.HasItem<Rope>().Should().BeFalse();
    }
}
