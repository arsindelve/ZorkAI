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
using Model.Movement;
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
        var engine = new GameEngine<TGame, TContext>(new TakeDropParser(), _narrator.Object,
            Mock.Of<IAITakeAndAndDropParser>(), Mock.Of<IParseConversation>(), Mock.Of<ISecretsManager>(), jev,
            turnLogger: Mock.Of<ICloudWatchLogger<TurnLog>>(),
            itemProcessorFactory: new ItemProcessorFactory(Mock.Of<IAITakeAndAndDropParser>()),
            startingWorld: StartingWorld.Bare);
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

    /// <summary>
    ///     As the live parser does: "take ..." and "drop ..." with the first noun, "go ..." with a direction, anything
    ///     else is nothing.
    /// </summary>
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
                "go" => new MoveIntent { Direction = noun == "east" ? Direction.E : Direction.W },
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
        game.Context.LastNoun = lamp.NounsForMatching[0];

        await game.GetResponse("drop the sack with everything in it");

        jev.Questions.Should().NotBeEmpty().And.NotContain(q => q.Contains("\"it\" means"));
        game.Context.Items.Should().Contain(lamp).And.NotContain(sack);
    }

    [Ignore("\"them\" is not understood yet")]
    [Test]
    public async Task Should_KeepTheRest_When_ThemIsOneObjectTheResolverWouldNotRewrite()
    {
        // "take sack. take bottle. examine sack. drop them": Jev says the sack, which is singular, so the word stays.
        var game = Zork<Kitchen>(new LiteralJev(FakeJev.Answering("sack", 0.95, gameThing: 0.95)));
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

    /// <summary>Jev answering that "them" is what the game told it the player has just taken.</summary>
    private static LiteralJev ThemIsTheRun() => new(FakeJev.Answering("things_just_taken", 0.95, gameThing: 0.95));

    [Ignore("\"them\" is not understood yet")]
    [TestCase("go east", "take sack", "take bottle", "drop them")]
    [TestCase("go east", "take sack and bottle", "drop them")]
    [TestCase("go east", "go west", "go east", "take sack", "take bottle", "drop them")]
    public async Task Should_KeepWhatWasTakenInAnotherRoom_When_DroppingThem(params string[] commands)
    {
        var game = Zork<LivingRoom>(ThemIsTheRun());
        await game.GetResponse("take sword");

        foreach (var command in commands)
            await game.GetResponse(command);

        game.Context.Items.Select(i => i.GetType()).Should().Equal(typeof(Sword));
    }

    [Ignore("\"them\" is not understood yet")]
    [Test]
    public async Task Should_KeepWhatWasTakenOnAnEarlierVisit_When_DroppingThem()
    {
        var game = Zork<LivingRoom>(ThemIsTheRun());
        ((ICanContainItems)game.Context.CurrentLocation).ItemPlacedHere(Repository.GetItem<Egg>());

        foreach (var command in new[]
                     { "take sword", "go east", "go west", "take lantern", "take egg", "drop them" })
            await game.GetResponse(command);

        game.Context.Items.Select(i => i.GetType()).Should().Equal(typeof(Sword));
    }

    [Ignore("\"them\" is not understood yet")]
    [Test]
    public async Task Should_KeepWhatWasTakenBeforeDropping_When_DroppingThem()
    {
        var game = PlanetfallIn<ElevatorLobby>(ThemIsTheRun());
        Held<UpperElevatorAccessCard>(game.Context);
        Held<KitchenAccessCard>(game.Context);
        var idCard = Held<IdCard>(game.Context);
        game.Context.RemoveItem(idCard);
        ((ICanContainItems)game.Context.CurrentLocation).ItemPlacedHere(idCard);

        foreach (var command in new[]
                 {
                     "take id card", "drop upper elevator access card", "drop kitchen card",
                     "take upper elevator access card", "take kitchen card", "drop them"
                 })
            await game.GetResponse(command);

        game.Context.HasItem<IdCard>().Should().BeTrue();
        game.Context.HasItem<UpperElevatorAccessCard>().Should().BeFalse();
        game.Context.HasItem<KitchenAccessCard>().Should().BeFalse();
    }

    /// <summary>Putting one of them back leaves the others: they are still what the player has just taken.</summary>
    [Ignore("\"them\" is not understood yet")]
    [Test]
    public async Task Should_DropTheOthers_When_OneOfThemIsAlreadyDropped()
    {
        var game = Zork<LivingRoom>(ThemIsTheRun());
        ((ICanContainItems)game.Context.CurrentLocation).ItemPlacedHere(Repository.GetItem<Egg>());
        Held<NastyKnife>(game.Context);

        foreach (var command in new[] { "take sword", "take lantern", "take egg", "drop sword", "drop them" })
            await game.GetResponse(command);

        game.Context.Items.Select(i => i.GetType()).Should().Equal(typeof(NastyKnife));
    }

    /// <summary>Issue #248: walking on does not change what "them" is.</summary>
    [Ignore("\"them\" is not understood yet")]
    [Test]
    public async Task Should_DropWhatWasTakenNextDoor_When_NothingWasTakenSince()
    {
        var game = Zork<Kitchen>(ThemIsTheRun());
        Held<Sword>(game.Context);

        foreach (var command in new[] { "take sack", "take bottle", "go west", "drop them" })
            await game.GetResponse(command);

        game.Context.Items.Select(i => i.GetType()).Should().Equal(typeof(Sword));
        Repository.GetLocation<LivingRoom>().HasItem<BrownSack>().Should().BeTrue();
        Repository.GetLocation<LivingRoom>().HasItem<Bottle>().Should().BeTrue();
    }

    private GameEngine<ZorkI, ZorkIContext> AskedWhichLanternToDrop()
    {
        var game = Zork<Kitchen>(new LiteralJev());
        Held<Lantern>(game.Context);
        Held<BurnedOutLantern>(game.Context);
        Held<NastyKnife>(game.Context);
        return game;
    }

    [TestCase("examine the lantern")]
    [TestCase("examine the brass lantern")]
    [TestCase("drop the knife and the lanterns", typeof(NastyKnife))]
    [TestCase("lantern")]
    public async Task Should_DropNeitherLantern_When_TheReplyIsNotAnAnswer(string reply, params Type[] dropped)
    {
        var game = AskedWhichLanternToDrop();
        (await game.GetResponse("drop lantern")).Should().Contain("Do you mean");

        await game.GetResponse(reply);

        game.Context.Items.Select(i => i.GetType()).Should()
            .BeEquivalentTo(new[] { typeof(Lantern), typeof(BurnedOutLantern), typeof(NastyKnife) }.Except(dropped));
    }

    [TestCase("brass", typeof(Lantern))]
    [TestCase("the burned-out one", typeof(BurnedOutLantern))]
    [TestCase("drop the brass lantern", typeof(Lantern))]
    public async Task Should_DropTheLanternPicked_When_TheReplySaysWhich(string reply, Type dropped)
    {
        var game = AskedWhichLanternToDrop();
        await game.GetResponse("drop lantern");

        await game.GetResponse(reply);

        game.Context.Items.Select(i => i.GetType()).Should()
            .BeEquivalentTo(new[] { typeof(Lantern), typeof(BurnedOutLantern), typeof(NastyKnife) }.Where(t => t != dropped));
    }

    /// <summary>The live game rebuilds the engine for every command, so the question has to survive being saved.</summary>
    [Test]
    public async Task Should_TellJevTheQuestion_When_TheGameWasSavedBeforeTheReply()
    {
        var asked = AskedWhichLanternToDrop();
        await asked.GetResponse("drop lantern");
        var saved = asked.SaveGame();
        var jev = new LiteralJev();
        var restored = Zork<Kitchen>(jev);
        restored.RestoreGame(saved);

        await restored.GetResponse("brass");

        jev.States.Should().Contain(s => s.Contains("Do you mean the brass lantern or the burned-out lantern?"));
        restored.Context.HasItem<Lantern>().Should().BeFalse();
        restored.Context.HasItem<BurnedOutLantern>().Should().BeTrue();
    }

    [TestCase("take the bottle and the spaceship", false)]
    [TestCase("drop the bottle and the unicorn", true)]
    public async Task Should_AnswerForIt_When_TheGameKnowsNoSuchThing(string command, bool held)
    {
        var game = Zork<Kitchen>(new LiteralJev());
        if (held)
            Held<Bottle>(game.Context);

        var response = await game.GetResponse(command);

        game.Context.HasItem<Bottle>().Should().Be(!held);
        response.Should().Contain("NARRATOR");
    }

    [TestCase("take the bottle")]
    [TestCase("take the bottle and the sack")]
    [TestCase("take the bottle and the sack but not the spaceship")]
    public async Task Should_NotMentionAnythingElse_When_TheGameKnowsAllThatIsAsked(string command)
    {
        var game = Zork<Kitchen>(new LiteralJev());

        (await game.GetResponse(command)).Should().Contain("Taken").And.NotContain("NARRATOR");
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

    /// <summary>In the dark the player can't know there is no spaceship, and the game must not say so.</summary>
    [Test]
    public async Task Should_SayOnlyThatItIsDark_When_TakingSomethingUnknownInTheDark()
    {
        var game = Zork<Attic>(new LiteralJev());

        (await game.GetResponse("take the rope and the spaceship")).Should().Contain("too dark")
            .And.NotContain("NARRATOR");
    }
}
