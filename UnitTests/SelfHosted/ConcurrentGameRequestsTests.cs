using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ChatLambda;
using CloudWatch;
using CloudWatch.Model;
using GameEngine;
using GameEngine.Item;
using GameEngine.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Model.AIGeneration;
using Model.AIParsing;
using Model.Intent;
using Model.Interface;
using Model.Item;
using Model.Web;
using SecretsManager;
using StellarPatrol;
using ZorkAI.Jev;
using ZorkOne;
using ZorkOne.GlobalCommand;
using PlanetfallChronometer = global::Planetfall.Item.Feinstein.Chronometer;
using PlanetfallContext = global::Planetfall.PlanetfallContext;
using PlanetfallGame = global::Planetfall.PlanetfallGame;
using PlanetfallStartup = global::Planetfall_Lambda.Startup;
using StationfallChronometer = global::Stationfall.Item.Duffy.Chronometer;
using StationfallContext = global::Stationfall.StationfallContext;
using StationfallGame = global::Stationfall.StationfallGame;
using StationfallStartup = global::Stationfall_Lambda.Startup;
using EscapeRoomStartup = global::EscapeRoom_Lambda.Startup;
using ZorkStartup = global::Lambda.Startup;

namespace UnitTests.SelfHosted;

/// <summary>
///     A game backend hosted the way the self-hosted servers run it - its real Startup, routing and
///     controllers, serving requests concurrently - with several players at once.
///     <para>
///     The game world is <see cref="Repository" />, which is static: one world per process. Under AWS
///     Lambda that never mattered, because an instance serves one request at a time. A Kestrel host
///     serves them concurrently, so two sessions' requests used to build, restore, change and save the
///     same world at the same time. Four Zork sessions started together crashed with "An item with the
///     same key has already been added. Key: ZorkOne.Location.MazeLocation.TreasureRoom", and one
///     session's turn could be saved, or reported, with another session's world in it.
///     </para>
///     <para>
///     <b>Deterministic.</b> The proof is the interleaving tests: each stops one session's request at a
///     chosen point, lets another session's request run or queue, and checks whose world each one ended up
///     with. They wait on events (a hold being reached, <see cref="GameWorldLock.WhenWaiting" />), never on
///     the clock; <c>WaitAsync(Patience)</c> only turns a hang into a failure. Sessions and saved games are
///     kept in memory, and no test may touch the disk (TearDown checks the save directory was never made).
///     The production engines still roll their own dice, as every engine does, so no assertion here depends
///     on a roll: the one random value they report, the clock, is pinned per session where it is compared.
///     </para>
///     <para>
///     The two tests that race real threads (<see cref="Should_StartEveryNewSession_When_ManyArriveAtOnce" />
///     and <see cref="Should_ShowEachSessionOnlyItsOwnGame_When_ManyRehydrateAndPlayAtOnce" />) are
///     [Explicit] stress tests, not proof: racing threads can only make the old failure likely.
///     </para>
///     <para>
///     Environment variables are process-global; each test restores what it found. The assembly runs with
///     LevelOfParallelism(1), so nothing else reads them, or the Repository, meanwhile.
///     </para>
/// </summary>
[TestFixture]
public class ConcurrentGameRequestsTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private static readonly string[] EnvironmentVariables =
    [
        SelfHostedMode.EnvironmentVariableName,
        SelfHostedStorage.SaveDirectoryVariable,
        "OPENAI_BASE_URL",
        "ZORKAI_PROVIDER",
        "OPEN_AI_KEY",
        JevApiKey.EnvironmentVariable
    ];

    private static readonly Backend Zork = new("Zork", "/ZorkOne", "West Of House", "zork1_session",
        web => web.UseStartup<ZorkStartup>(), Narrates: true);

    private static readonly Backend Planetfall = new("Planetfall", "/Planetfall", "Deck Nine", "planetfall_session",
        web => web.UseStartup<PlanetfallStartup>(),
        new GameClock(ProductionEngine<PlanetfallGame, PlanetfallContext>, Repository.GetItem<PlanetfallChronometer>),
        Narrates: true);

    private static readonly Backend Stationfall = new("Stationfall", "/Stationfall", "Deck Twelve", "stationfall_session",
        web => web.UseStartup<StationfallStartup>(),
        new GameClock(ProductionEngine<StationfallGame, StationfallContext>, Repository.GetItem<StationfallChronometer>));

    private static readonly Backend EscapeRoom = new("EscapeRoom", "/EscapeRoom", "Reception", "escaperoom_session",
        web => web.UseStartup<EscapeRoomStartup>());

    private readonly Dictionary<string, string?> _originalEnvironment = new();
    private string _neverUsedSaveDirectory = null!;

    [SetUp]
    public void SetUp()
    {
        foreach (var name in EnvironmentVariables)
            _originalEnvironment[name] = Environment.GetEnvironmentVariable(name);

        // Every host keeps sessions and saved games in memory (see GameHost.Start), so nothing should ever
        // create this. It is set so that, if something did reach for the disk, it would land here, where
        // TearDown notices, and not in the developer's ~/.zorkai.
        _neverUsedSaveDirectory =
            Path.Combine(Path.GetTempPath(), "zorkai-concurrency-" + Guid.NewGuid().ToString("N"));

        // Self-hosted, as the docker-compose backends run, with nothing for the model client to reach:
        // every request here is either answered without AI or sent with NoGeneratedResponses.
        Environment.SetEnvironmentVariable(SelfHostedMode.EnvironmentVariableName, "true");
        Environment.SetEnvironmentVariable(SelfHostedStorage.SaveDirectoryVariable, _neverUsedSaveDirectory);
        Environment.SetEnvironmentVariable("OPENAI_BASE_URL", "http://127.0.0.1:9/v1");
        Environment.SetEnvironmentVariable("ZORKAI_PROVIDER", null);
        Environment.SetEnvironmentVariable("OPEN_AI_KEY", null);
        Environment.SetEnvironmentVariable(JevApiKey.EnvironmentVariable, null);

        Repository.Reset();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var (name, value) in _originalEnvironment)
            Environment.SetEnvironmentVariable(name, value);

        Repository.Reset();

        Directory.Exists(_neverUsedSaveDirectory).Should().BeFalse(
            "these tests keep every session and saved game in memory, so nothing may write to disk");
    }

    private static IEnumerable<Backend> AllBackends()
    {
        return [Zork, Planetfall, Stationfall, EscapeRoom];
    }

    /// <summary>The games whose clock is world state: it lives on the chronometer, in the Repository.</summary>
    private static IEnumerable<Backend> BackendsThatKeepTime()
    {
        return AllBackends().Where(backend => backend.Clock is not null);
    }

    /// <summary>The games with a narrator voice, and so a <c>narrate</c> endpoint.</summary>
    private static IEnumerable<Backend> BackendsThatNarrate()
    {
        return AllBackends().Where(backend => backend.Narrates);
    }

    // ---------------------------------------------------------------------------------------------
    // Stress: racing real threads through each backend's production engine. Explicit, because racing
    // threads can only make the old failure likely; the deterministic tests below are the proof.
    // ---------------------------------------------------------------------------------------------

    private const string StressOnly =
        "Stress test: races real threads, so it can only make the old failure likely. The deterministic " +
        "interleaving tests in this class are the proof; run this by hand when changing the lock.";

    /// <summary>
    ///     The reported crash: several players opening the game at the same moment. Each GET builds an
    ///     engine, building one resets and repopulates the static Repository, and concurrent builds
    ///     collided on its dictionaries: HTTP 500. The deterministic proof is
    ///     <see cref="Should_BuildOneNewGameAtATime_When_TwoPlayersStartTogether" />.
    /// </summary>
    [TestCaseSource(nameof(AllBackends))]
    [Explicit(StressOnly)]
    public async Task Should_StartEveryNewSession_When_ManyArriveAtOnce(Backend backend)
    {
        await using var host = await GameHost.Start(backend);

        for (var round = 0; round < 4; round++)
        {
            var replies = await Task.WhenAll(Enumerable.Range(0, 16).Select(i => host.Get($"new-{round}-{i}")))
                .WaitAsync(Patience);

            foreach (var reply in replies)
            {
                reply.Status.Should().Be(HttpStatusCode.OK, $"every new {backend} session should start, but one got: {reply.Body}");
                reply.LocationName.Should().Be(backend.StartingRoom);
            }
        }
    }

    /// <summary>
    ///     Returning players (GET rehydrate), players taking turns (POST) and new players, all at once,
    ///     each in their own session. In the games that keep time every session's clock is different, and
    ///     the clock is world state, so a session that reports or saves a time other than its own ran
    ///     with somebody else's world.
    /// </summary>
    [TestCaseSource(nameof(AllBackends))]
    [Explicit(StressOnly)]
    public async Task Should_ShowEachSessionOnlyItsOwnGame_When_ManyRehydrateAndPlayAtOnce(Backend backend)
    {
        await using var host = await GameHost.Start(backend);

        var sessions = Enumerable.Range(0, 8).Select(i => $"s{i}").ToList();
        var lastSeen = new Dictionary<string, Reply>();
        for (var i = 0; i < sessions.Count; i++)
        {
            // Serially, so it is right. Clocks 20 ticks apart, so no two sessions ever share one.
            host.SeedSession(sessions[i], clock: 4500 + 20 * i);
            (await host.Post(sessions[i], "look")).Status.Should().Be(HttpStatusCode.OK);
            lastSeen[sessions[i]] = await host.Get(sessions[i]);
        }

        var returning = sessions.Where((_, i) => i % 2 == 0).ToList();
        var playing = sessions.Where((_, i) => i % 2 == 1).ToList();

        for (var round = 0; round < 3; round++)
        {
            var gets = returning.ToDictionary(s => s, s => host.Get(s));
            var posts = playing.ToDictionary(s => s, s => host.Post(s, "wait"));
            var arrivals = Enumerable.Range(0, 4).Select(i => host.Get($"arrival-{round}-{i}")).ToList();

            await Task.WhenAll(gets.Values.Concat(posts.Values).Concat(arrivals)).WaitAsync(Patience);

            foreach (var reply in gets.Values.Concat(posts.Values).Concat(arrivals).Select(t => t.Result))
                reply.Status.Should().Be(HttpStatusCode.OK, $"no {backend} request should fail, but one got: {reply.Body}");

            foreach (var arrival in arrivals)
                arrival.Result.LocationName.Should().Be(backend.StartingRoom);

            foreach (var (session, get) in gets)
            {
                get.Result.LocationName.Should().Be(lastSeen[session].LocationName);
                get.Result.Time.Should().Be(lastSeen[session].Time,
                    $"{session} came back to its own game, so it should see its own clock");
            }

            foreach (var (session, post) in posts)
            {
                post.Result.LocationName.Should().Be(backend.StartingRoom);
                if (backend.Clock is not null)
                    post.Result.Time.Should().Be(await host.SavedClock(session),
                        $"the clock {session}'s turn reported should be the clock it saved");
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Deterministic interleavings: one session's request is stopped mid-turn while another runs.
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    ///     The reported crash, made deterministic. Building an engine resets and repopulates the static
    ///     Repository, so two new sessions must never build theirs at the same time. Session A's GET is
    ///     stopped after its engine is built (the controller has it) and before its response, and session B
    ///     arrives: B must queue until A is done, not build a second world over A's. Racing threads, as in
    ///     <see cref="Should_StartEveryNewSession_When_ManyArriveAtOnce" />, turned the overlap into
    ///     "An item with the same key has already been added"; this checks the overlap itself.
    /// </summary>
    [TestCaseSource(nameof(AllBackends))]
    public async Task Should_BuildOneNewGameAtATime_When_TwoPlayersStartTogether(Backend backend)
    {
        await using var host = await GameHost.Start(backend);

        var hold = host.Sessions.HoldWhileReading("a");
        var first = host.Get("a");
        await hold.Reached.WaitAsync(Patience);

        var second = host.Get("b");
        try
        {
            await RanOrQueued(second);
            second.IsCompleted.Should().BeFalse(
                "B's new game would have been built over the world A's request was still using");
        }
        finally
        {
            hold.Release();
        }

        foreach (var reply in new[] { await first.WaitAsync(Patience), await second.WaitAsync(Patience) })
        {
            reply.Status.Should().Be(HttpStatusCode.OK, reply.Body);
            reply.LocationName.Should().Be(backend.StartingRoom);
        }
    }

    /// <summary>
    ///     Only game requests take the lock. "/" is what the docker-compose healthcheck polls, with a
    ///     five-second timeout; a slow local model can hold one turn for longer than that, and a health
    ///     check queued behind it would report a working backend as unhealthy.
    /// </summary>
    [TestCaseSource(nameof(AllBackends))]
    public async Task Should_AnswerTheRootEndpoint_When_ATurnIsInProgress(Backend backend)
    {
        await using var host = await GameHost.Start(backend);

        var hold = host.Sessions.HoldAfterSaving("a");
        var turn = host.Post("a", "look");
        await hold.Reached.WaitAsync(Patience);
        try
        {
            var root = host.GetRoot();
            await RanOrQueued(root);
            root.IsCompleted.Should().BeTrue("the health check must never queue behind a turn");
            (await root).Status.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            hold.Release();
        }

        (await turn.WaitAsync(Patience)).Status.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    ///     Narrating a response calls the voice provider, which can take seconds (its client allows 15), and
    ///     never touches the game world. The web client asks for it right after every response, so if it
    ///     held the world, the player's next turn, and every other player's, would wait for the voice.
    /// </summary>
    [TestCaseSource(nameof(BackendsThatNarrate))]
    public async Task Should_LeaveTheWorldFree_When_ANarrationIsInProgress(Backend backend)
    {
        var narrator = new HoldingNarrator();
        await using var host = await GameHost.Start(backend,
            services => services.AddSingleton<ITextToSpeechClient>(narrator));

        var hold = narrator.HoldWhileSpeaking();
        var narration = host.Narrate(new NarrationRequest("You are standing in an open field.", null,
            HoldingNarrator.Token));

        await TheWorldIsFreeWhileHeld(host, hold, narration);
    }

    /// <summary>
    ///     Listing a session's saved games reads storage and never touches the game world, so it must not hold
    ///     the world while it waits on that storage.
    /// </summary>
    [TestCaseSource(nameof(AllBackends))]
    public async Task Should_LeaveTheWorldFree_When_ListingSavedGames(Backend backend)
    {
        var savedGames = new HoldingSavedGames();
        await using var host = await GameHost.Start(backend,
            services => services.AddSingleton<ISavedGameRepository>(savedGames));

        var hold = savedGames.HoldWhileListing();
        await TheWorldIsFreeWhileHeld(host, hold, host.ListSavedGames("a"));
    }

    /// <summary>The same, deleting a saved game.</summary>
    [TestCaseSource(nameof(AllBackends))]
    public async Task Should_LeaveTheWorldFree_When_DeletingASavedGame(Backend backend)
    {
        var savedGames = new HoldingSavedGames();
        await using var host = await GameHost.Start(backend,
            services => services.AddSingleton<ISavedGameRepository>(savedGames));

        var hold = savedGames.HoldWhileDeleting();
        await TheWorldIsFreeWhileHeld(host, hold, host.DeleteSavedGame("a", "save-1"));
    }

    /// <summary>
    ///     A request held part-way through work that has nothing to do with the game world must not be
    ///     holding the world, and another player's turn must run to the end meanwhile.
    /// </summary>
    private static async Task TheWorldIsFreeWhileHeld(GameHost host, Hold hold, Task<Reply> heldRequest)
    {
        await hold.Reached.WaitAsync(Patience);
        try
        {
            GameWorldLock.IsHeld.Should().BeFalse(
                "a request that never touches the game world must not keep players' turns waiting");

            (await host.Post("player", "look").WaitAsync(Patience)).Status.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            hold.Release();
        }

        (await heldRequest.WaitAsync(Patience)).Status.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    ///     Session B's turn is stopped after its world has been loaded and before it is saved, and session A
    ///     opens its mailbox meanwhile. B's game must still have a closed mailbox, and A's an open one.
    ///     <para>
    ///     Zork answers "open mailbox" only through the AI parser, so this host runs Zork's engine with the
    ///     deterministic <see cref="TestParser" /> the engine tests use. The Startup, routing, controller,
    ///     session storage and save/restore are the production ones.
    ///     </para>
    /// </summary>
    [Test]
    public async Task Should_KeepAZorkTurnInProgressToItsOwnGame_When_AnotherSessionTakesATurn()
    {
        var parser = new HoldingParser(new ZorkOneGlobalCommandFactory());
        await using var host = await GameHost.Start(Zork,
            services => services.AddScoped<IGameEngine>(_ => DeterministicZorkEngine(parser)));

        (await host.Post("a", "look")).Status.Should().Be(HttpStatusCode.OK);
        (await host.Post("b", "look")).Status.Should().Be(HttpStatusCode.OK);

        var hold = parser.HoldOn("examine mailbox");
        var bTurn = host.Post("b", "examine mailbox");
        await hold.Reached.WaitAsync(Patience);

        var aTurn = host.Post("a", "open mailbox");
        await RanOrQueued(aTurn);
        hold.Release();

        var b = await bTurn.WaitAsync(Patience);
        var a = await aTurn.WaitAsync(Patience);

        b.Response.Should().Contain("The small mailbox is closed.");
        a.Response.Should().Contain("Opening the small mailbox reveals a leaflet.");
        (await MailboxIsOpenInSavedGame(host, "a", parser)).Should().BeTrue("session A opened its mailbox");
        (await MailboxIsOpenInSavedGame(host, "b", parser)).Should().BeFalse(
            "session B never touched its mailbox; A's open one must not have been saved into B's game");
    }

    /// <summary>
    ///     The same, with the other request a returning player's GET (rehydrate) rather than a turn: session
    ///     A's "open mailbox" is stopped mid-turn while session B reconnects. Restoring B used to replace the
    ///     world under A's turn, so A's turn was saved with B's closed mailbox in it.
    /// </summary>
    [Test]
    public async Task Should_KeepAZorkTurnInProgressToItsOwnGame_When_AnotherSessionRehydrates()
    {
        var parser = new HoldingParser(new ZorkOneGlobalCommandFactory());
        await using var host = await GameHost.Start(Zork,
            services => services.AddScoped<IGameEngine>(_ => DeterministicZorkEngine(parser)));

        (await host.Post("a", "look")).Status.Should().Be(HttpStatusCode.OK);
        (await host.Post("b", "look")).Status.Should().Be(HttpStatusCode.OK);

        var hold = parser.HoldOn("open mailbox");
        var aTurn = host.Post("a", "open mailbox");
        await hold.Reached.WaitAsync(Patience);

        var bReturns = host.Get("b");
        await RanOrQueued(bReturns);
        hold.Release();

        var a = await aTurn.WaitAsync(Patience);
        var b = await bReturns.WaitAsync(Patience);

        a.Response.Should().Contain("Opening the small mailbox reveals a leaflet.");
        b.Status.Should().Be(HttpStatusCode.OK);
        (await MailboxIsOpenInSavedGame(host, "a", parser)).Should().BeTrue(
            "session A opened its mailbox; B's world, restored mid-turn, must not have been saved over it");
        (await MailboxIsOpenInSavedGame(host, "b", parser)).Should().BeFalse("session B never touched its mailbox");
    }

    /// <summary>
    ///     Planetfall and Stationfall keep their clock on the chronometer, in the Repository, and every
    ///     response reports it. Session B's turn is stopped after it has saved and before it builds its
    ///     response; session A takes a turn meanwhile. B must report B's time, not A's. Production engine.
    /// </summary>
    [TestCaseSource(nameof(BackendsThatKeepTime))]
    public async Task Should_ReportATurnsOwnClock_When_AnotherSessionTakesATurn(Backend backend)
    {
        await TheTimeATurnInProgressReportsIsItsOwn(backend, (host, other) => host.Post(other, "wait"));
    }

    /// <summary>The same, with the other request a returning player's GET (rehydrate).</summary>
    [TestCaseSource(nameof(BackendsThatKeepTime))]
    public async Task Should_ReportATurnsOwnClock_When_AnotherSessionRehydrates(Backend backend)
    {
        await TheTimeATurnInProgressReportsIsItsOwn(backend, (host, other) => host.Get(other));
    }

    private async Task TheTimeATurnInProgressReportsIsItsOwn(Backend backend,
        Func<GameHost, string, Task<Reply>> otherRequest)
    {
        await using var host = await GameHost.Start(backend);

        // Two sessions whose clocks are far enough apart that no turn or two can bring them together.
        host.SeedSession("a", clock: 4650);
        host.SeedSession("b", clock: 4500);

        var hold = host.Sessions.HoldAfterSaving("b");
        var bTurn = host.Post("b", "wait");
        await hold.Reached.WaitAsync(Patience);

        var other = otherRequest(host, "a");
        await RanOrQueued(other);
        hold.Release();

        var b = await bTurn.WaitAsync(Patience);
        (await other.WaitAsync(Patience)).Status.Should().Be(HttpStatusCode.OK);

        b.Status.Should().Be(HttpStatusCode.OK);
        var bClock = await host.SavedClock("b");
        bClock.Should().NotBe(await host.SavedClock("a"), "the test needs the two sessions' clocks to differ");
        b.Time.Should().Be(bClock, $"B's {backend} turn should report B's own clock, which it saved");
    }

    // ---------------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    ///     Waits until the other request has either finished (nothing kept it out of the world while the
    ///     first was mid-turn) or is queued behind the one in progress. Either way it has had its chance to
    ///     interfere, and the held request can go on. Both are events, so this never consults the clock;
    ///     <see cref="Patience" /> only turns a hang into a failure.
    /// </summary>
    private static async Task RanOrQueued(Task other)
    {
        await Task.WhenAny(other, GameWorldLock.WhenWaiting(1)).WaitAsync(Patience);
    }

    /// <summary>
    ///     Whether the mailbox is open in the world a session has saved: the world its next request runs
    ///     in. Asked of the saved world rather than of the game because "examine mailbox" reaches the
    ///     mailbox through the session's own room object, so it can read correctly even when the saved
    ///     Repository - which movement, actors and every Repository.GetItem caller use - is another
    ///     session's.
    /// </summary>
    private static async Task<bool> MailboxIsOpenInSavedGame(GameHost host, string sessionId, IIntentParser parser)
    {
        var saved = await host.Sessions.GetSessionState(sessionId, Zork.SessionTable);
        saved.Should().NotBeNull();

        DeterministicZorkEngine(parser).RestoreGame(Decode(saved!));
        return ((IOpenAndClose)Repository.GetItem<Mailbox>()).IsOpen;
    }

    /// <summary>
    ///     Zork's engine as <see cref="EngineTestsBase" /> builds it - the deterministic test parser and no
    ///     AI anywhere - for scenarios the production parser could only answer through a model.
    /// </summary>
    private static GameEngine<ZorkI, ZorkIContext> DeterministicZorkEngine(IIntentParser parser)
    {
        var engine = new GameEngine<ZorkI, ZorkIContext>(
            parser,
            Mock.Of<IGenerationClient>(),
            Mock.Of<IAITakeAndAndDropParser>(),
            Mock.Of<IParseConversation>(),
            Mock.Of<ISecretsManager>(),
            turnLogger: Mock.Of<ICloudWatchLogger<TurnLog>>(),
            itemProcessorFactory: new ItemProcessorFactory(Mock.Of<IAITakeAndAndDropParser>()),
            startingWorld: StartingWorld.Bare)
        {
            CloudLoggingEnabled = false
        };

        // StartingWorld.Bare leaves the starting room un-Init()ed; its Init() is what puts the mailbox there.
        engine.Context.CurrentLocation.Init();
        return engine;
    }

    /// <summary>A game's production engine, built the way the backends' DI builds it in self-hosted mode.</summary>
    private static IGameEngine ProductionEngine<TGame, TContext>()
        where TGame : IInfocomGame, new()
        where TContext : class, IContext, new()
    {
        var engine = GameEngineBuilder.WithOpenAI<TGame, TContext>(NullLogger<GameEngine<TGame, TContext>>.Instance,
            new LocalSecretsManager(), Mock.Of<IParseConversation>());
        engine.CloudLoggingEnabled = false;
        return engine;
    }

    private static string Decode(string saved)
    {
        return Encoding.UTF8.GetString(Convert.FromBase64String(saved));
    }

    public sealed record Backend(
        string Name,
        string Route,
        string StartingRoom,
        string SessionTable,
        Action<IWebHostBuilder> UseStartup,
        GameClock? Clock = null,
        bool Narrates = false)
    {
        public override string ToString()
        {
            return Name;
        }
    }

    /// <summary>
    ///     How to read and set a game's clock, which lives on its chronometer item in the Repository.
    ///     Both games start that clock at random, so the tests pin it to tell sessions apart.
    /// </summary>
    public sealed record GameClock(Func<IGameEngine> NewEngine, Func<ChronometerBase> Chronometer);

    public sealed record Reply(HttpStatusCode Status, string Body)
    {
        private JsonElement Json => JsonDocument.Parse(Body).RootElement;

        public string Response => Json.GetProperty("response").GetString()!;

        public string LocationName => Json.GetProperty("locationName").GetString()!;

        public int Time => Json.GetProperty("time").GetInt32();
    }

    /// <summary>One backend on an in-process test server, with its sessions on disk as in self-hosted play.</summary>
    private sealed class GameHost : IAsyncDisposable
    {
        private readonly Backend _backend;
        private readonly HttpClient _client;
        private readonly IHost _host;

        private GameHost(IHost host, Backend backend, HoldableSessionRepository sessions)
        {
            _host = host;
            _backend = backend;
            Sessions = sessions;
            _client = host.GetTestClient();
        }

        public HoldableSessionRepository Sessions { get; }

        public async ValueTask DisposeAsync()
        {
            _client.Dispose();
            await _host.StopAsync();
            _host.Dispose();
        }

        /// <summary>
        ///     Starts the backend with sessions and saved games in memory, in place of the self-hosted
        ///     file stores, so no test touches the disk. <paramref name="overrides" /> run last, so a test
        ///     can swap in its own saved-game store or narrator.
        /// </summary>
        public static async Task<GameHost> Start(Backend backend, Action<IServiceCollection>? overrides = null)
        {
            var sessions = new HoldableSessionRepository();

            var host = new HostBuilder()
                .ConfigureWebHost(web =>
                {
                    web.UseTestServer();
                    backend.UseStartup(web);
                    web.ConfigureTestServices(services =>
                    {
                        services.AddSingleton<ISessionRepository>(sessions);
                        services.AddSingleton<ISavedGameRepository>(new HoldingSavedGames());
                        overrides?.Invoke(services);
                    });
                })
                .Build();

            await host.StartAsync();
            return new GameHost(host, backend, sessions);
        }

        public Task<Reply> Get(string sessionId)
        {
            return Send(() => _client.GetAsync($"{_backend.Route}?sessionId={sessionId}"));
        }

        public Task<Reply> GetRoot()
        {
            return Send(() => _client.GetAsync("/"));
        }

        public Task<Reply> Post(string sessionId, string input)
        {
            return Send(() => _client.PostAsJsonAsync(_backend.Route,
                new GameRequest(input, sessionId, NoGeneratedResponses: true)));
        }

        public Task<Reply> Narrate(NarrationRequest request)
        {
            return Send(() => _client.PostAsJsonAsync($"{_backend.Route}/narrate", request));
        }

        public Task<Reply> ListSavedGames(string sessionId)
        {
            return Send(() => _client.GetAsync($"{_backend.Route}/saveGame?sessionId={sessionId}"));
        }

        public Task<Reply> DeleteSavedGame(string sessionId, string savedGameId)
        {
            return Send(() => _client.DeleteAsync($"{_backend.Route}/saveGame/{savedGameId}?sessionId={sessionId}"));
        }

        /// <summary>
        ///     Saves a new game for the session with its clock pinned. Only while no request is in flight:
        ///     building the engine here uses the same static Repository the server does.
        /// </summary>
        public void SeedSession(string sessionId, int clock)
        {
            if (_backend.Clock is not { } gameClock)
                return;

            var engine = gameClock.NewEngine();
            gameClock.Chronometer().CurrentTime = clock;
            var saved = Convert.ToBase64String(Encoding.UTF8.GetBytes(engine.SaveGame()));
            Sessions.WriteSessionState(sessionId, saved, _backend.SessionTable).GetAwaiter().GetResult();
        }

        /// <summary>The clock in the world a session has saved. Only while no request is in flight.</summary>
        public async Task<int> SavedClock(string sessionId)
        {
            var saved = await Sessions.GetSessionState(sessionId, _backend.SessionTable);
            saved.Should().NotBeNull();

            var engine = _backend.Clock!.NewEngine();
            engine.RestoreGame(Decode(saved!));
            return engine.CurrentTime;
        }

        /// <summary>
        ///     The test server hands an exception thrown before the response started straight to the client;
        ///     Kestrel turns it into a 500. Report it the way a player would have seen it.
        /// </summary>
        private static async Task<Reply> Send(Func<Task<HttpResponseMessage>> request)
        {
            try
            {
                var response = await request();
                return new Reply(response.StatusCode, await response.Content.ReadAsStringAsync());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new Reply(HttpStatusCode.InternalServerError, ex.ToString());
            }
        }
    }

    /// <summary>A request held at a chosen point until the test lets it go.</summary>
    private sealed class Hold
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => _reached.Task;

        public void Release()
        {
            _released.TrySetResult();
        }

        public Task Wait()
        {
            _reached.TrySetResult();
            return _released.Task;
        }
    }

    /// <summary>
    ///     Session storage in memory, behaving as the self-hosted file store does (the session state, and
    ///     a history appended turn by turn). It can hold a session's request at two points: as it reads the
    ///     session (the controller has built its engine and not yet loaded the game), and just after it
    ///     saves the game (it has stored the turn and not yet built the response it reports).
    /// </summary>
    private sealed class HoldableSessionRepository : ISessionRepository
    {
        private readonly ConcurrentDictionary<string, Hold> _readHolds = new();
        private readonly ConcurrentDictionary<(string Table, string Session), string> _states = new();
        private readonly ConcurrentDictionary<(string Table, string Session), string> _steps = new();
        private readonly ConcurrentDictionary<string, Hold> _writeHolds = new();

        public async Task<string?> GetSessionState(string sessionId, string tableName)
        {
            if (_readHolds.TryRemove(sessionId, out var hold))
                await hold.Wait();

            return _states.GetValueOrDefault((tableName, sessionId));
        }

        public async Task WriteSessionState(string sessionId, string gameData, string tableName)
        {
            _states[(tableName, sessionId)] = gameData;

            if (_writeHolds.TryRemove(sessionId, out var hold))
                await hold.Wait();
        }

        public Task WriteSessionStep(string sessionId, long turnIndex, string input, string output, string tableName)
        {
            var step = $"[{turnIndex}] > {input}{Environment.NewLine}{output}{Environment.NewLine}{Environment.NewLine}";
            _steps.AddOrUpdate((tableName, sessionId), step, (_, history) => history + step);
            return Task.CompletedTask;
        }

        public Task<string> GetSessionStepsAsText(string sessionId, string tableName)
        {
            return Task.FromResult(_steps.GetValueOrDefault((tableName, sessionId), string.Empty));
        }

        public Hold HoldWhileReading(string sessionId)
        {
            var hold = new Hold();
            _readHolds[sessionId] = hold;
            return hold;
        }

        public Hold HoldAfterSaving(string sessionId)
        {
            var hold = new Hold();
            _writeHolds[sessionId] = hold;
            return hold;
        }
    }

    /// <summary>
    ///     A narrator voice that signs every response with one token and can hold a narration while it is
    ///     "speaking", the slow call to the voice provider.
    /// </summary>
    private sealed class HoldingNarrator : ITextToSpeechClient
    {
        public const string Token = "signed-by-this-server";

        private Hold? _hold;

        public async Task<NarrationAudio?> Synthesize(string text, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _hold, null) is { } hold)
                await hold.Wait();

            return new NarrationAudio([1, 2, 3], "audio/mpeg");
        }

        public Task<string?> CreateNarrationToken(string response, string? locationName)
        {
            return Task.FromResult<string?>(Token);
        }

        public Task<bool> IsNarrationTokenValid(string response, string? locationName, string? token)
        {
            return Task.FromResult(token == Token);
        }

        public Hold HoldWhileSpeaking()
        {
            var hold = new Hold();
            _hold = hold;
            return hold;
        }
    }

    /// <summary>Saved-game storage with no saves in it, able to hold a listing or a deletion.</summary>
    private sealed class HoldingSavedGames : ISavedGameRepository
    {
        private Hold? _deleting;
        private Hold? _listing;

        public Task<string?> GetSavedGame(string id, string sessionId, string tableName)
        {
            return Task.FromResult<string?>(null);
        }

        public Task<string> SaveGame(string? id, string clientId, string name, string gameData, string tableName)
        {
            return Task.FromResult(id ?? "save-1");
        }

        public async Task<List<(string Id, string Name, DateTime SavedOn)>> GetSavedGames(string sessionId,
            string tableName)
        {
            if (Interlocked.Exchange(ref _listing, null) is { } hold)
                await hold.Wait();

            return [];
        }

        public async Task DeleteSavedGameAsync(string id, string sessionId, string tableName)
        {
            if (Interlocked.Exchange(ref _deleting, null) is { } hold)
                await hold.Wait();
        }

        public Hold HoldWhileListing()
        {
            var hold = new Hold();
            _listing = hold;
            return hold;
        }

        public Hold HoldWhileDeleting()
        {
            var hold = new Hold();
            _deleting = hold;
            return hold;
        }
    }

    /// <summary>The deterministic test parser, able to hold a turn when it reaches parsing.</summary>
    private sealed class HoldingParser(IGlobalCommandFactory gameCommands) : TestParser(gameCommands)
    {
        private readonly ConcurrentDictionary<string, Hold> _holds = new();

        public Hold HoldOn(string input)
        {
            var hold = new Hold();
            _holds[input] = hold;
            return hold;
        }

        public override async Task<IntentBase> DetermineComplexIntentType(string? input, string locationDescription,
            string sessionId)
        {
            if (input is not null && _holds.TryRemove(input, out var hold))
                await hold.Wait();

            return await base.DetermineComplexIntentType(input, locationDescription, sessionId);
        }
    }
}
