using GameEngine;
using IntegrationTests.Outcomes;
using Model.AIParsing;
using Model.AIGeneration.Requests;
using Model.Interface;
using Model.Item;
using Model.Location;
using Planetfall;
using ZorkAI.Jev;
using ZorkAI.OpenAI;
using ZorkOne;

namespace IntegrationTests.Pronouns;

/// <summary>Keeps the sessions sound. No network, so these run in CI.</summary>
[TestFixture]
public class PronounPlayCorpusIntegrityTests
{
    [Test]
    public void EverySessionIsDifferent()
    {
        PronounPlayCorpus.All.Should().NotBeEmpty();
        PronounPlayCorpus.All.Select(s => s.Id).Should().OnlyHaveUniqueItems();
        PronounPlayCorpus.All
            .Select(s => string.Join('|', [s.Game, s.Room, ..s.Holding, "/", ..s.Here, "/", ..s.Commands]))
            .Should().OnlyHaveUniqueItems();
    }

    [Test]
    public void EverySessionNamesRealThingsAndRooms()
    {
        foreach (var session in PronounPlayCorpus.All)
        {
            session.Game.Should().BeOneOf("zork1", "planetfall");
            session.Commands.Should().NotBeEmpty(session.Id);
            session.Categories.Should().NotBeEmpty(session.Id);
            session.Held.Should().NotBeEmpty(session.Id);
            session.Invoking(s => s.ItemNames.Select(s.ItemType).Concat(s.RoomNames.Select(s.RoomType)).ToList())
                .Should().NotThrow(session.Id);
        }
    }
}

/// <summary>
///     Types every session of <c>Corpus/play.json</c> into the whole engine (<see cref="LiveGame" />) and checks what the
///     player is left holding. Run all of it with <c>--filter "TestCategory=PronounPlay"</c>, or one family with
///     <c>--filter "TestCategory=which-one"</c>. Needs <c>TYPESAFE_API_KEY</c> and an OpenAI key.
/// </summary>
[TestFixture]
[Explicit("Calls Jev and the live OpenAI command parser")]
[Category("PronounPlay")]
[NonParallelizable] // every session rebuilds the static Repository
public class PronounPlayCorpusTests
{
    public static IEnumerable<TestCaseData> Sessions() => PronounPlayCorpus.All.Select(session =>
        session.Categories.Aggregate(new TestCaseData(session).SetName(session.Id), (data, c) => data.SetCategory(c)));

    [TestCaseSource(nameof(Sessions))]
    public Task Session(PronounSession session) => Plays(session, jevSilent: false);

    /// <summary>
    ///     The same sessions with Jev giving no answer at all, so that every pronoun, take and drop goes to its GPT
    ///     fallback. The game must end in the same state: a fallback that is only reached when Jev is down is
    ///     otherwise never played.
    /// </summary>
    [TestCaseSource(nameof(Sessions))]
    [Category("JevSilent")]
    public Task SessionWithJevSilent(PronounSession session) => Plays(session, jevSilent: true);

    private static async Task Plays(PronounSession session, bool jevSilent)
    {
        var (game, context) = Start(session, jevSilent);
        var lastReply = await LiveGame.Play(game, [..session.Commands]);

        var held = context.Items.Select(i => i.GetType().Name).Order().ToList();
        session.Held.Select(h => string.Join(", ", h.Order())).Should()
            .Contain(string.Join(", ", held), "that is what the player must be left holding");

        foreach (var (container, items) in session.In ?? new Dictionary<string, IReadOnlyList<string>>())
            ((ICanContainItems)Item(container)).Items.Select(i => i.GetType().Name).Should().Contain(items);
        foreach (var (item, on) in session.On ?? new Dictionary<string, bool>())
            ((ITurnOffAndOn)Item(item)).IsOn.Should().Be(on, $"the {item} must be {(on ? "on" : "off")}");
        foreach (var (item, open) in session.Open ?? new Dictionary<string, bool>())
            ((IOpenAndClose)Item(item)).IsOpen.Should().Be(open, $"the {item} must be {(open ? "open" : "closed")}");
        if (session.EndsIn is { } room)
            context.CurrentLocation.GetType().Name.Should().Be(room);
        if (session.AnswersForUnknown is { } answers)
            lastReply.Contains(nameof(AskedForSomethingUnknown)).Should().Be(answers, lastReply);
        return;

        IItem Item(string name) => Repository.GetItem(session.ItemType(name));
    }

    private static (IGameEngine, IContext) Start(PronounSession session, bool jevSilent)
    {
        IAITakeAndAndDropParser? listParser = jevSilent ? new OpenAITakeAndDropListParser(null) : null;
        Func<IJevClient, IJevClient>? jevAs = jevSilent ? _ => new SilentJev() : null;
        if (session.Game == "zork1")
        {
            var zork = LiveGame.Start<ZorkI, ZorkIContext>(listParser: listParser, jevAs: jevAs);
            SetUp(session, zork.Context);
            return (zork, zork.Context);
        }

        var planetfall = LiveGame.Start<PlanetfallGame, PlanetfallContext>(listParser: listParser, jevAs: jevAs);
        SetUp(session, planetfall.Context);
        return (planetfall, planetfall.Context);
    }

    private static void SetUp(PronounSession session, IContext context)
    {
        foreach (var item in context.Items.ToList())
            context.RemoveItem(item);

        // A room puts its own things in place when it is first built, so a room first entered halfway through the
        // session would take back the garlic this session put somewhere else.
        // The starting room is the exception: it waits for InitializeEngine, which a session does not call.
        context.CurrentLocation.Init();
        foreach (var room in session.AllRooms)
            Room(room);

        context.CurrentLocation = Room(session.RoomType(session.Room));
        LiveGame.Put(context, Items(session.Holding));
        LiveGame.Put((ICanContainItems)context.CurrentLocation, Items(session.Here));
        foreach (var (room, items) in session.There ?? new Dictionary<string, IReadOnlyList<string>>())
            LiveGame.Put((ICanContainItems)Room(session.RoomType(room)), Items(items));
        foreach (var container in Items(session.Opened ?? []))
            ((IOpenAndClose)container).IsOpen = true;
        return;

        IItem[] Items(IEnumerable<string> names) => names.Select(n => Repository.GetItem(session.ItemType(n))).ToArray();

        // The Repository only builds a room from its generic method, which also puts the room's own things in it.
        ILocation Room(Type room) => (ILocation)typeof(Repository).GetMethods()
            .Single(m => m is { Name: nameof(Repository.GetLocation), IsGenericMethod: true })
            .MakeGenericMethod(room).Invoke(null, null)!;
    }
}
