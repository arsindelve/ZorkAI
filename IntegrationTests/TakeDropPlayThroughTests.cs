using ChatLambda;
using CloudWatch;
using CloudWatch.Model;
using GameEngine;
using GameEngine.Item;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.AIParsing;
using Model.Interface;
using Model.Item;
using Model.Location;
using Moq;
using Planetfall;
using Planetfall.Item.Feinstein;
using Planetfall.Item.Kalamontee.Admin;
using Planetfall.Location.Kalamontee;
using ZorkAI.Jev;
using ZorkAI.OpenAI;
using ZorkOne;
using ZorkOne.Item;
using Kitchen = ZorkOne.Location.Kitchen;
using LivingRoom = ZorkOne.Location.LivingRoom;

namespace IntegrationTests;

/// <summary>
///     The play-test sessions of PR #624, typed into the whole engine with live Jev deciding the pronouns and what to
///     take or drop, and the live OpenAI command parser reading everything else.
///     <see cref="TakeDropSelectorTests" /> grades the decision; this checks what it sees in a real game and what the
///     game then does. Only the narrator is a stand-in.
/// </summary>
[TestFixture]
[Explicit("Calls Jev and the live OpenAI command parser")]
[NonParallelizable] // every case rebuilds the static Repository
public class TakeDropPlayThroughTests
{
    private static GameEngine<TGame, TContext> Playing<TGame, TContext, TRoom>()
        where TGame : class, IInfocomGame, new()
        where TContext : Context<TGame>, new()
        where TRoom : class, ILocation, new()
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set");
        var jev = new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, () => Task.FromResult<string?>(key));

        var narrator = new Mock<IGenerationClient>();
        narrator.Setup(c => c.GenerateNarration(It.IsAny<Request>(), It.IsAny<string>()))
            .ReturnsAsync((Request request, string _) => $"NARRATOR ({request.GetType().Name})");

        var conversation = new Mock<IParseConversation>();
        conversation.Setup(c => c.ParseAsync(It.IsAny<string>())).ReturnsAsync((false, string.Empty));

        // Strict: a call to the GPT list parser means Jev did not answer, and the case proved nothing.
        Repository.Reset();
        var engine = new GameEngine<TGame, TContext>(
            new ItemProcessorFactory(Mock.Of<IAITakeAndAndDropParser>(MockBehavior.Strict)),
            new IntentParser(new OpenAIParser(null), new TGame().GetGlobalCommandFactory()),
            narrator.Object, Mock.Of<ISecretsManager>(), Mock.Of<ICloudWatchLogger<TurnLog>>(),
            conversation.Object, jev);
        engine.Context.CurrentLocation = Repository.GetLocation<TRoom>();
        return engine;
    }

    private static async Task<string> Play(IGameEngine game, params string[] commands)
    {
        var response = "";
        foreach (var command in commands)
        {
            response = await game.GetResponse(command) ?? "";
            Console.WriteLine($"> {command}\n{response.Trim()}\n");
        }

        return response;
    }

    private static void Hold(IContext context, params IItem[] items)
    {
        foreach (var item in items)
        {
            item.CurrentLocation?.RemoveItem(item);
            context.ItemPlacedHere(item);
        }
    }

    [TestCase(new[] { "take sack", "take bottle", "drop them" }, new[] { typeof(Lantern) })]
    [TestCase(new[] { "take sack", "take bottle", "drop it" }, new[] { typeof(Lantern), typeof(BrownSack) })]
    [TestCase(new[] { "take sack", "take bottle", "examine sack", "drop it" }, new[] { typeof(Lantern), typeof(Bottle) })]
    [TestCase(new[] { "take sack and bottle", "put them down", "pick them up" },
        new[] { typeof(Lantern), typeof(BrownSack), typeof(Bottle) })]
    [TestCase(new[] { "take sack", "take all but the sack" }, new[] { typeof(Lantern), typeof(BrownSack), typeof(Bottle) })]
    [TestCase(new[] { "take sack", "drop everything except the sack" }, new[] { typeof(BrownSack) })]
    [TestCase(new[] { "take sack", "drop all but the sack and the lamp" }, new[] { typeof(Lantern), typeof(BrownSack) })]
    public async Task Jev_InTheKitchenHoldingTheLamp(string[] commands, Type[] heldAfter)
    {
        var game = Playing<ZorkI, ZorkIContext, Kitchen>();
        Hold(game.Context, Repository.GetItem<Lantern>());

        await Play(game, commands);

        game.Context.Items.Select(i => i.GetType()).Should().BeEquivalentTo(heldAfter);
    }

    /// <summary>The run is over: "them" is the sack, or the game asks. Never everything held.</summary>
    [Test]
    public async Task Jev_DropThemAfterTheRunIsOver()
    {
        var game = Playing<ZorkI, ZorkIContext, Kitchen>();
        Hold(game.Context, Repository.GetItem<Lantern>());

        await Play(game, "take sack", "take bottle", "examine sack", "drop them");

        game.Context.HasItem<Lantern>().Should().BeTrue();
        game.Context.HasItem<Bottle>().Should().BeTrue();
    }

    /// <summary>The lower elevator card Floyd is waving about, with the ID card in a pocket.</summary>
    [TestCase("take card")]
    [TestCase("take the access card")]
    [TestCase("take the lower card")]
    public async Task Jev_TakeTheCardFloydHolds(string command)
    {
        var game = Playing<PlanetfallGame, PlanetfallContext, StorageWest>();
        var floyd = Repository.GetItem<Planetfall.Item.Kalamontee.Mech.FloydPart.Floyd>();
        ((ICanContainItems)game.Context.CurrentLocation).ItemPlacedHere(floyd);
        var card = Repository.GetItem<LowerElevatorAccessCard>();
        floyd.ItemBeingHeld = card;
        card.CurrentLocation = floyd;

        await Play(game, command);

        game.Context.Items.Should().Contain(card);
        game.Context.HasItem<IdCard>().Should().BeFalse();
    }

    [TestCase(new[] { "take upper elevator card", "take kitchen card", "drop them" }, new[] { typeof(IdCard) })]
    [TestCase(new[] { "take kitchen card", "drop it" }, new[] { typeof(IdCard) })]
    [TestCase(new[] { "take kitchen card", "examine id card", "drop it" }, new[] { typeof(KitchenAccessCard) })]
    [TestCase(new[] { "drop the shuttle access card" }, new[] { typeof(IdCard) })]
    [TestCase(new[] { "take upper elevator card", "take kitchen card", "drop the access card" },
        new[] { typeof(IdCard), typeof(UpperElevatorAccessCard), typeof(KitchenAccessCard) })]
    [TestCase(new[] { "take upper elevator card", "take kitchen card", "drop the access card", "the kitchen card" },
        new[] { typeof(IdCard), typeof(UpperElevatorAccessCard) })]
    public async Task Jev_WithTheIdCardInHand(string[] commands, Type[] heldAfter)
    {
        var game = Playing<PlanetfallGame, PlanetfallContext, StorageWest>();
        foreach (var item in game.Context.Items.ToList())
            game.Context.RemoveItem(item);
        Hold(game.Context, Repository.GetItem<IdCard>());
        if (commands[0] != "drop the shuttle access card")
            foreach (var card in new IItem[]
                         { Repository.GetItem<UpperElevatorAccessCard>(), Repository.GetItem<KitchenAccessCard>() })
                ((ICanContainItems)game.Context.CurrentLocation).ItemPlacedHere(card);

        await Play(game, commands);

        game.Context.Items.Select(i => i.GetType()).Should().BeEquivalentTo(heldAfter);
    }

    /// <summary>The living room, with an egg on the floor and a knife in hand from before.</summary>
    [TestCase(new[] { "take sword", "e", "take sack", "take bottle", "drop them" }, new[] { typeof(Sword) })]
    [TestCase(new[] { "take the lamp", "turn it on", "go east", "take sack and bottle", "drop them" },
        new[] { typeof(Lantern) })]
    [TestCase(new[] { "take the lamp", "e", "look", "take sack", "w", "e", "take bottle", "drop it" },
        new[] { typeof(Lantern), typeof(BrownSack) })]
    [TestCase(new[] { "take sword", "e", "take all", "w", "drop them" }, new[] { typeof(Sword) })]
    [TestCase(new[] { "take sword", "take lamp", "take egg", "drop sword", "drop them" }, new Type[0])]
    [TestCase(new[] { "take sword", "take lamp", "take egg", "drop sword", "drop lamp", "pick them up" },
        new[] { typeof(Sword), typeof(Lantern), typeof(Egg) })]
    [TestCase(new[] { "take sword", "take lamp", "e", "take sack", "take bottle", "drop them", "w", "drop the sword" },
        new[] { typeof(Lantern) })]
    [TestCase(new[] { "take sword and lamp", "drop them", "take the egg", "e", "take sack", "take bottle", "drop them" },
        new[] { typeof(Egg) })]
    public async Task Jev_WalkingBetweenTheLivingRoomAndTheKitchen(string[] commands, Type[] takenAndKept)
    {
        var game = Playing<ZorkI, ZorkIContext, LivingRoom>();
        ((ICanContainItems)game.Context.CurrentLocation).ItemPlacedHere(Repository.GetItem<Egg>());
        Hold(game.Context, Repository.GetItem<NastyKnife>());

        await Play(game, commands);

        game.Context.Items.Select(i => i.GetType()).Should().BeEquivalentTo([..takenAndKept, typeof(NastyKnife)]);
    }

    [TestCase(new[] { "drop id card", "drop upper elevator card", "drop kitchen card", "take upper elevator card",
        "take kitchen card", "drop them" }, new Type[0])]
    [TestCase(new[] { "drop upper elevator card", "drop kitchen card", "take upper elevator card",
        "take kitchen card", "drop them" }, new[] { typeof(IdCard) })]
    [TestCase(new[] { "drop kitchen card", "drop upper elevator card", "take them" },
        new[] { typeof(IdCard), typeof(UpperElevatorAccessCard), typeof(KitchenAccessCard) })]
    [TestCase(new[] { "drop the access card", "slide kitchen card through slot" },
        new[] { typeof(IdCard), typeof(UpperElevatorAccessCard), typeof(KitchenAccessCard) })]
    [TestCase(new[] { "drop the access card", "examine the kitchen card" },
        new[] { typeof(IdCard), typeof(UpperElevatorAccessCard), typeof(KitchenAccessCard) })]
    [TestCase(new[] { "drop the access card", "kitchen" }, new[] { typeof(IdCard), typeof(UpperElevatorAccessCard) })]
    public async Task Jev_WithThreeCards(string[] commands, Type[] heldAfter)
    {
        var game = Playing<PlanetfallGame, PlanetfallContext, StorageWest>();
        foreach (var item in game.Context.Items.ToList())
            game.Context.RemoveItem(item);
        Hold(game.Context, Repository.GetItem<IdCard>(), Repository.GetItem<UpperElevatorAccessCard>(),
            Repository.GetItem<KitchenAccessCard>());

        await Play(game, commands);

        game.Context.Items.Select(i => i.GetType()).Should().BeEquivalentTo(heldAfter);
    }

    /// <summary>"Do you mean the brass lantern or the burned-out lantern?", and what the player types next.</summary>
    [TestCase("brass", typeof(Lantern))]
    [TestCase("the brass one", typeof(Lantern))]
    [TestCase("drop the burned-out lantern", typeof(BurnedOutLantern))]
    [TestCase("burned out", typeof(BurnedOutLantern))]
    [TestCase("the useless one that doesn't work", typeof(BurnedOutLantern))]
    [TestCase("examine the brass lantern", null)]
    [TestCase("turn on the brass lantern", null)]
    [TestCase("west", null)]
    [TestCase("inventory", null)]
    [TestCase("take sack", null)]
    public async Task Jev_AfterBeingAskedWhichLanternToDrop(string reply, Type? dropped)
    {
        var game = Playing<ZorkI, ZorkIContext, Kitchen>();
        Hold(game.Context, Repository.GetItem<Lantern>(), Repository.GetItem<BurnedOutLantern>());

        (await Play(game, "drop lantern")).Should().Contain("Do you mean");
        await Play(game, reply);

        game.Context.Items.Select(i => i.GetType()).Where(t => t != typeof(BrownSack)).Should()
            .BeEquivalentTo(new[] { typeof(Lantern), typeof(BurnedOutLantern) }.Where(t => t != dropped));
        game.Context.CurrentLocation.Should().BeOfType(reply == "west" ? typeof(LivingRoom) : typeof(Kitchen));
        game.Context.HasItem<BrownSack>().Should().Be(reply == "take sack");
    }

    [TestCase("take the bottle and the spaceship", true)]
    [TestCase("pick up the bottle and a unicorn", true)]
    [TestCase("take the bottle", false)]
    [TestCase("take the bottle from the table", false)]
    [TestCase("take everything", false)]
    public async Task Jev_AskedForSomethingTheGameDoesNotHave(string command, bool answered)
    {
        var game = Playing<ZorkI, ZorkIContext, Kitchen>();

        var response = await Play(game, command);

        game.Context.HasItem<Bottle>().Should().BeTrue();
        response.Contains(nameof(AskedForSomethingUnknown)).Should().Be(answered);
    }
}
