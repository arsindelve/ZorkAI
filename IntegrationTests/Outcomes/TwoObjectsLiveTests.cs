using GameEngine;
using Model.Interface;
using Model.Item;
using Planetfall.Item.Kalamontee.Admin;
using Planetfall.Location.Kalamontee;
using ZorkOne.Item;
using ZorkOne.Location;
using ZorkOne.Location.MazeLocation;

namespace IntegrationTests.Outcomes;

/// <summary>
///     Commands about two things (put this in that, unlock this with that, tie this to that), by what they did to
///     the world. Each is said the ways a player would say it, through the live parser; the whole fixture runs again
///     with Jev silent, so that the same commands go through every fallback.
///     <para>
///     A handler that knows one verb and one preposition passes the unit tests, which type exactly that. When a case
///     fails here, pin the parser's shape in a unit test and fix what the handlers share, not the one handler.
///     </para>
/// </summary>
[TestFixture(false)]
[TestFixture(true)]
[Explicit("Calls the live OpenAI command parser and Jev")]
[Category("LiveOutcomes")]
[NonParallelizable]
public class TwoObjectsLiveTests(bool jevSilent)
{
    [TearDown]
    public void TearDown() => Repository.Reset();

    public sealed record Scene(string Name, Game Game, Action<IContext> SetUp, Func<IContext, bool> Done,
        string[] Commands)
    {
        public override string ToString() => Name;
    }

    private static T Get<T>() where T : class, IItem, new() => Repository.GetItem<T>();

    private static void At<T>(IContext context, Game game) => LiveWorld.StandIn(context, game, typeof(T));

    private static readonly Scene[] Scenes =
    [
        new("leaflet in the mailbox", Game.Zork,
            context =>
            {
                At<WestOfHouse>(context, Game.Zork);
                Get<Mailbox>().IsOpen = true;
                LiveWorld.Hold(context, Get<Leaflet>());
            },
            _ => Get<Mailbox>().Items.Contains(Get<Leaflet>()),
            [
                "put the leaflet in the mailbox", "place the leaflet inside the mailbox",
                "insert the leaflet into the mailbox", "drop the leaflet in the mailbox",
                "stick the leaflet in the mailbox", "put the leaflet back in the mailbox",
                "return the leaflet to the mailbox", "stuff the leaflet into the mailbox"
            ]),

        new("sword in the trophy case", Game.Zork,
            context =>
            {
                At<LivingRoom>(context, Game.Zork);
                Get<TrophyCase>().IsOpen = true;
                LiveWorld.Hold(context, Get<Sword>());
            },
            _ => Get<TrophyCase>().Items.Contains(Get<Sword>()),
            [
                "put the sword in the trophy case", "place the sword in the case", "put the sword into the trophy case",
                "store the sword in the trophy case", "set the sword inside the case", "put sword in case"
            ]),

        new("grating unlocked with the key", Game.Zork,
            context =>
            {
                At<GratingRoom>(context, Game.Zork);
                LiveWorld.Hold(context, Get<SkeletonKey>());
            },
            _ => !Get<Grating>().IsLocked,
            [
                "unlock the grating with the key", "unlock the grate with the skeleton key",
                "unlock the grating using the key", "use the key to unlock the grating",
                "use the skeleton key on the grating", "open the grating's lock with the key",
                "turn the key in the grating"
            ]),

        new("rope tied to the railing", Game.Zork,
            context =>
            {
                At<DomeRoom>(context, Game.Zork);
                LiveWorld.Hold(context, Get<Rope>());
            },
            _ => Get<Rope>().TiedToRailing,
            [
                "tie the rope to the railing", "tie the rope to the rail", "attach the rope to the railing",
                "fasten the rope to the railing", "secure the rope to the railing", "tie the rope around the railing",
                "knot the rope to the railing", "tie rope to railing", "hitch the rope to the railing"
            ]),

        new("boat inflated with the pump", Game.Zork,
            context =>
            {
                At<DamBase>(context, Game.Zork);
                LiveWorld.PutHere(context, Get<PileOfPlastic>());
                LiveWorld.Hold(context, Get<AirPump>());
            },
            _ => Get<PileOfPlastic>().IsInflated,
            [
                "inflate the boat with the pump", "inflate the plastic with the air pump",
                "pump up the boat with the pump", "use the pump to inflate the boat", "blow up the boat with the pump",
                "use the pump on the pile of plastic", "fill the boat with air using the pump",
                "inflate the pile of plastic using the pump"
            ]),

        new("bolt turned with the wrench", Game.Zork,
            context =>
            {
                At<Dam>(context, Game.Zork);
                Get<ControlPanel>().GreenBubbleGlowing = true;
                LiveWorld.Hold(context, Get<Wrench>());
            },
            _ => Repository.GetLocation<Dam>().SluiceGatesOpen,
            [
                "turn the bolt with the wrench", "use the wrench on the bolt", "use the wrench to turn the bolt",
                "loosen the bolt with the wrench", "turn bolt with wrench", "unscrew the bolt with the wrench",
                "twist the bolt with the wrench", "rotate the bolt using the wrench"
            ]),

        new("lunch given to the cyclops", Game.Zork,
            context =>
            {
                // The room is internal to the game, so it is asked for by name.
                LiveWorld.StandIn(context, Game.Zork,
                    typeof(Cyclops).Assembly.GetType("ZorkOne.Location.MazeLocation.CyclopsRoom", true)!);
                LiveWorld.Hold(context, Get<Lunch>());
            },
            context => !context.Items.Contains(Get<Lunch>()),
            [
                "give the lunch to the cyclops", "give the cyclops the lunch", "feed the lunch to the cyclops",
                "offer the lunch to the cyclops", "hand the cyclops the lunch", "feed the cyclops the lunch",
                "hand the lunch to the cyclops", "give lunch to cyclops"
            ]),

        new("kitchen card through the slot", Game.Planetfall,
            context =>
            {
                At<MessHall>(context, Game.Planetfall);
                LiveWorld.Hold(context, Get<KitchenAccessCard>());
            },
            _ => Get<KitchenDoor>().IsOpen,
            [
                "slide the kitchen access card through the slot", "swipe the kitchen card through the slot",
                "use the kitchen card on the slot", "run the kitchen card through the slot",
                "pass the card through the slot", "slide card through slot", "use the kitchen access card in the slot"
            ])
    ];

    // A card is slid through the slot, never put in it: the original refuses (SLOT-F, planetfall/globals.zil:1366).
    [TestCase("put the kitchen card in the slot")]
    [TestCase("insert the kitchen access card into the slot")]
    [TestCase("stick the kitchen card in the slot")]
    [TestCase("place the kitchen card inside the slot")]
    public async Task PuttingTheCardInTheSlot_IsRefused(string command)
    {
        var (engine, context) = LiveWorld.Start(Game.Planetfall, jevSilent);
        At<MessHall>(context, Game.Planetfall);
        LiveWorld.Hold(context, Get<KitchenAccessCard>());

        var reply = await LiveGame.Play(engine, command);

        Get<KitchenDoor>().IsOpen.Should().BeFalse(reply);
        reply.Should().Contain("shallow");
    }

    public static IEnumerable<TestCaseData> Cases() =>
        Scenes.SelectMany(scene => scene.Commands.Select(command =>
            new TestCaseData(scene, command).SetName($"{scene}: {command}")));

    [TestCaseSource(nameof(Cases))]
    public async Task DoesWhatWasAsked(Scene scene, string command)
    {
        var (engine, context) = LiveWorld.Start(scene.Game, jevSilent);
        scene.SetUp(context);
        scene.Done(context).Should().BeFalse("the scene must start with it still to do");

        var reply = await LiveGame.Play(engine, command);

        scene.Done(context).Should().BeTrue(reply);
    }

    // One word for two things, in each place a thing can be named: the game asks which, and the answer finishes
    // the command.
    [TestCase("kitchen")]
    [TestCase("the kitchen card")]
    [TestCase("the kitchen access card")]
    [TestCase("the kitchen one")]
    public async Task TheFirstThingCouldBeTwo_TheAnswerFinishesTheCommand(string answer)
    {
        var (engine, context) = LiveWorld.Start(Game.Planetfall, jevSilent);
        At<MessHall>(context, Game.Planetfall);
        LiveWorld.Hold(context, Get<KitchenAccessCard>(), Get<UpperElevatorAccessCard>());

        var question = await LiveGame.Play(engine, "slide the card through the slot");
        question.Should().Contain("Do you mean");

        var reply = await LiveGame.Play(engine, answer);

        Get<KitchenDoor>().IsOpen.Should().BeTrue(reply);
    }

    [TestCase("nasty")]
    [TestCase("the nasty knife")]
    [TestCase("the nasty one")]
    public async Task TheSecondThingCouldBeTwo_TheAnswerFinishesTheCommand(string answer)
    {
        var (engine, context) = LiveWorld.Start(Game.Zork, jevSilent);
        At<TrollRoom>(context, Game.Zork);
        LiveWorld.Hold(context, Get<NastyKnife>(), Get<RustyKnife>());

        var question = await LiveGame.Play(engine, "attack the troll with the knife");
        question.Should().Contain("Do you mean").And.Contain("nasty knife").And.Contain("rusty knife");

        var reply = await LiveGame.Play(engine, answer);

        reply.Should().NotContain("Do you mean").And.NotContain("NARRATOR");
    }
}
