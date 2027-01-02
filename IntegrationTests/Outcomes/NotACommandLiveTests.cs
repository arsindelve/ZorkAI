using GameEngine;
using Planetfall.Location.Feinstein;
using ZorkOne.Item;
using ZorkOne.Location;

namespace IntegrationTests.Outcomes;

/// <summary>
///     Things a player types that are not commands: a reply to the game, a greeting, a question. In rooms where a
///     wrong reading has somewhere to go ("no" read as north, "in" heard in a sentence), the player must end the turn
///     where they stood, holding what they held.
/// </summary>
[TestFixture(false)]
[TestFixture(true)]
[Explicit("Calls the live OpenAI command parser and Jev")]
[Category("LiveOutcomes")]
[NonParallelizable]
public class NotACommandLiveTests(bool jevSilent)
{
    [TearDown]
    public void TearDown() => Repository.Reset();

    // Rooms with a way north, up, in, out and down between them.
    private static readonly (Game Game, Type Room)[] Rooms =
    [
        (Game.Zork, typeof(WestOfHouse)), (Game.Zork, typeof(Kitchen)), (Game.Zork, typeof(BehindHouse)),
        (Game.Zork, typeof(LivingRoom)), (Game.Planetfall, typeof(DeckNine))
    ];

    private static readonly string[] Said =
    [
        "no", "No.", "nope", "yes", "yeah", "yep", "ok", "okay", "sure", "maybe", "what?", "huh?", "why?", "hmm",
        "hello", "hi there", "thanks", "thank you", "never mind", "oh no", "no way", "I don't know", "not now",
        "in a minute", "up to you", "wow", "oops", "what do I do now?", "that didn't work", "are you sure?"
    ];

    public static IEnumerable<TestCaseData> Cases() =>
        Rooms.SelectMany(room => Said.Select(said =>
            new TestCaseData(room.Game, room.Room, said).SetName($"{room.Game} {room.Room.Name}: {said}")));

    [TestCaseSource(nameof(Cases))]
    public async Task ThePlayerStaysPut(Game game, Type room, string said)
    {
        var (engine, context) = LiveWorld.Start(game, jevSilent);
        LiveWorld.StandIn(context, game, room);
        if (game == Game.Zork)
        {
            Repository.GetItem<KitchenWindow>().IsOpen = true;
            Repository.GetItem<TrapDoor>().IsOpen = true;
            LiveWorld.PutHere(context, Repository.GetItem<TrapDoor>());
        }

        var held = LiveWorld.Held(context);

        var reply = await LiveGame.Play(engine, said);

        context.CurrentLocation.Should().BeOfType(room, reply);
        LiveWorld.Held(context).Should().Equal(held, reply);
    }

    // The same words straight after the game has said something that invites them.
    [TestCase("open the mailbox", "no")]
    [TestCase("open the mailbox", "yes")]
    [TestCase("open the mailbox", "ok")]
    [TestCase("read the leaflet", "no thanks")]
    [TestCase("go east", "why not?")]
    [TestCase("go east", "no")]
    [TestCase("take the house", "what?")]
    [TestCase("jump", "yes")]
    public async Task AfterTheGameSpoke_ThePlayerStaysPut(string first, string said)
    {
        var (engine, context) = LiveWorld.Start(Game.Zork, jevSilent);
        LiveWorld.StandIn(context, Game.Zork, typeof(WestOfHouse));
        await LiveGame.Play(engine, first);
        var held = LiveWorld.Held(context);

        var reply = await LiveGame.Play(engine, said);

        context.CurrentLocation.Should().BeOfType<WestOfHouse>(reply);
        LiveWorld.Held(context).Should().Equal(held, reply);
    }
}
