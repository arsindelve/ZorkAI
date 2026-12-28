using System.Reflection;
using ChatLambda;
using CloudWatch;
using CloudWatch.Model;
using GameEngine.IntentEngine;
using GameEngine.Item;
using GameEngine.Item.ItemProcessor;
using GameEngine.Pronouns;
using GameEngine.StaticCommand.Implementation;
using GameEngine.Turn;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Interface;
using Model.Movement;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Utilities;
using ZorkAI.Jev;
using ZorkAI.OpenAI;

namespace GameEngine;

/// <summary>
///     The engine takes the input, figures our what to do with it, adjusts the state of the game
///     as required, and returns the output. It has a single method for this: <see cref="GetResponse" />"
/// </summary>
/// <remarks>
///     Most of the work of figuring out what to do is deferred to the specific location we're in,
///     or the objects available in the locations, which are matched to the "noun" identified by the parser.
///     The state of the game is preserved in two places: the <see cref="Context" />, which is created by and
///     owned by the engine, and the repository, which contains all the items and locations in the game
///     (and their corresponding state). The <see cref="Repository" /> is static, self-contained and not owned by
///     anyone.
/// </remarks>
public class GameEngine<TInfocomGame, TContext> : IGameEngine, ITurnHost
    where TInfocomGame : IInfocomGame, new()
    where TContext : class, IContext, new()
{
    private readonly IItemProcessorFactory _itemProcessorFactory;
    private const int MaxRecentTurns = 5;
    private readonly ILogger<GameEngine<TInfocomGame, TContext>>? _logger;
    private readonly IIntentParser _parser;
    private readonly ISecretsManager _secretsManager;

    // Issue #612: Jev decides what "it", "him", "that"... stand for. Null without a Jev client, and
    // then (as when Jev gives no answer) the GPT resolver and ItProcessor work as they always have.
    private readonly ScopedPronounResolver? _scopedPronouns;

    private readonly Guid _turnCorrelationId = Guid.NewGuid();
    private readonly OpenAITakeAndDropListParser _openAITakeAndDropListParser;
    private readonly TakeDropSelector? _takeDropSelector;

    /// <summary>Reads replies to "which one?" with Jev; null leaves it to matching words.</summary>
    private readonly WhichOneReply? _whichOneReply;
    private readonly ConversationHandler _conversationHandler;

    /// <summary>The sentence being processed. Replaced for every sentence; never null.</summary>
    private TurnState _turn = new(null);

    /// <summary>The steps of a turn, in order. See <see cref="BuildTurnSteps" />.</summary>
    private readonly ITurnStep[] _turnSteps;

    /// <summary>The question the game is waiting on, if any (save name, "which one?").</summary>
    private readonly PendingQuestion _pendingQuestion;
    private TInfocomGame _gameInstance;
    private bool _lastResponseWasGenerated;
    private ICloudWatchLogger<TurnLog>? _turnLogger;

    public TContext Context { get; private set; }

    /// <summary>
    ///     The single guaranteed static fallback sentence for the engine error safety net (issue #271).
    ///     This is the one acceptable canned string: it is returned only when the AI narrator itself
    ///     cannot be reached (generation disabled, or it threw while producing the "oops" narration), so
    ///     that turn processing still returns a graceful, in-character 200 body instead of a hard failure.
    /// </summary>
    public const string EngineErrorFallbackMessage =
        "Something goes wrong, and for a moment the world seems to flicker. Perhaps try that a different way.";

    /// <summary>
    ///     The flat list of held item names, used by the web clients to render the player's hands.
    ///     Derived live from <see cref="Context" />.Items rather than stored, so the projection can
    ///     never drift from the authoritative game state. A stored copy previously went stale on the
    ///     GET no-turn rehydrate path (RestoreGame did not refresh it), reporting empty hands on
    ///     reconnect/refresh even while items were held (issue #230).
    /// </summary>
    public List<string> Inventory => Context.Items.Select(s => s.Name).ToList();

    /// <summary>
    ///     Explicit interface implementation to satisfy IGameEngine.Context requirement.
    /// </summary>
    IContext IGameEngine.Context => Context;

    IContext ITurnHost.Context => Context;

    IIntentParser ITurnHost.Parser => _parser;

    ILogger? ITurnHost.Logger => _logger;

    void ITurnHost.RestartAfterDeath(int deathCount) => RestartAfterDeath(deathCount);
    
    /// <param name="logger">Where the engine logs.</param>
    /// <param name="secretsManager">Reads the game's prompts and keys.</param>
    /// <param name="parseConversation">Finds who the player is talking to.</param>
    /// <param name="jevClient">
    ///     Jev, for pronoun resolution and for choosing what take/drop commands mean; null leaves both to GPT.
    /// </param>
    [ActivatorUtilitiesConstructor]
    public GameEngine(
        ILogger<GameEngine<TInfocomGame, TContext>> logger,
        ISecretsManager secretsManager,
        IParseConversation parseConversation,
        IJevClient? jevClient = null)
    {
        _logger = logger;
        _secretsManager = secretsManager;
        _scopedPronouns = jevClient is null ? null : new ScopedPronounResolver(jevClient);
        _takeDropSelector = jevClient is null ? null : new TakeDropSelector(jevClient);
        _whichOneReply = jevClient is null ? null : new WhichOneReply(jevClient);
        parseConversation.Logger = logger;
        _gameInstance = new TInfocomGame();
        Context = new TContext
        {
            Engine = this,
            Game = _gameInstance,
            Verbosity = Verbosity.Brief
        };

        Context.CurrentLocation.Init();
        Context.Init();
        _gameInstance.Init(Context);

        Runtime = Runtime.Web;
        IntroText = $"""
                     {_gameInstance.StartText}
                     {Context.CurrentLocation.GetDescription(Context)}
                     """;

        GenerationClient = new ChatGPTClient(_logger);
        GenerationClient.OnGenerate += () => _lastResponseWasGenerated = true;

        _openAITakeAndDropListParser = new OpenAITakeAndDropListParser(logger);
        _itemProcessorFactory = new ItemProcessorFactory(_openAITakeAndDropListParser, _takeDropSelector);
        _parser = new IntentParser(_gameInstance.GetGlobalCommandFactory(), _logger);
        _conversationHandler = new ConversationHandler(_logger, parseConversation, GenerationClient,
            _gameInstance.TalkableCharacterTypes);
        _pendingQuestion = new PendingQuestion(this, _whichOneReply);
        _turnSteps = BuildTurnSteps();
    }

    /// <summary>
    ///     Constructor for unit test dependency injection.
    /// </summary>
    /// <param name="itemProcessorFactory"></param>
    /// <param name="parser"></param>
    /// <param name="generationClient"></param>
    /// <param name="secretsManager"></param>
    /// <param name="turnLogger"></param>
    /// <param name="parseConversation"></param>
    /// <param name="jevClient">Jev, for pronouns and for what a take or drop means; null leaves both to GPT.</param>
    public GameEngine(
        IItemProcessorFactory itemProcessorFactory,
        IIntentParser parser,
        IGenerationClient generationClient,
        ISecretsManager secretsManager,
        ICloudWatchLogger<TurnLog> turnLogger,
        IParseConversation parseConversation,
        IJevClient? jevClient = null)
    {
        Repository.Reset();
        _scopedPronouns = jevClient is null ? null : new ScopedPronounResolver(jevClient);
        _takeDropSelector = jevClient is null ? null : new TakeDropSelector(jevClient);
        _whichOneReply = jevClient is null ? null : new WhichOneReply(jevClient);

        Context = new TContext { Engine = this };
        IntroText = string.Empty;
        _parser = parser;
        GenerationClient = generationClient;
        _secretsManager = secretsManager;
        var parseConversation1 = parseConversation;
        _gameInstance = (TInfocomGame)Context.Game;
        _gameInstance.Init(Context);
        _itemProcessorFactory = itemProcessorFactory;
        _turnLogger = turnLogger;
        _openAITakeAndDropListParser = null!;
        _conversationHandler = new ConversationHandler(null, parseConversation1, GenerationClient,
            _gameInstance.TalkableCharacterTypes);
        _pendingQuestion = new PendingQuestion(this, _whichOneReply);
        _turnSteps = BuildTurnSteps();
    }

    public int Score => Context.Score;

    public Runtime Runtime { get; set; }

    /// <summary>
    ///     Whether to emit CloudWatch turn/generation/parsing telemetry. On by default, and turned off
    ///     only by a composition root that knows it is running without AWS - today just the console in
    ///     self-hosted mode (issue #383).
    ///     <para>
    ///     Deliberately NOT derived from the AI endpoint configuration. OPENAI_BASE_URL and
    ///     ZORKAI_PROVIDER say where the *model* lives, which is a separate question from whether we
    ///     have AWS; OPENAI_BASE_URL in particular is a generic name that proxies and gateways also use.
    ///     Reading it here would let a deployed Lambda silently stop logging because someone pointed it
    ///     at an LLM proxy. Defaulting to true keeps every caller that does not opt out fully logged.
    ///     </para>
    /// </summary>
    public bool CloudLoggingEnabled { get; set; } = true;

    private bool _noGeneratedResponses;
    public bool NoGeneratedResponses
    {
        get => _noGeneratedResponses;
        set
        {
            _noGeneratedResponses = value;
            GenerationClient.IsDisabled = value;
        }
    }

    public string SessionTableName => _gameInstance.SessionTableName;

    public string IntroText { get; }

    public IGenerationClient GenerationClient { get; }

    public string LocationName => Context.CurrentLocation.Name;

    // Projection of Context.PreviousLocationName (mirrors LastMovementDirection below). It must
    // live on Context, not as an engine-only field, so it serializes/restores — otherwise the GET
    // no-turn rehydrate path leaves it null while POST returns it, losing the "came from" location
    // on reconnect (issue #250).
    public string? PreviousLocationName => Context.PreviousLocationName;

    public Direction? LastMovementDirection => Context.LastMovementDirection;

    public string LocationDescription => Context.CurrentLocation.GetDescriptionForGeneration(Context);

    public int Moves => Context.Moves;

    public long TurnSequence => Context.RequestSequence;

    public int CurrentTime => Context is ITimeBasedContext tc ? tc.CurrentTime : 0;

    public List<Direction> Exits => Context.CurrentLocation.Exits(Context);

    /// <summary>
    ///     Parse the input, determine the user's <see cref="IntentBase" /> and allow the
    ///     implementation of that specific intent to determine what to do next.
    ///     Supports multiple sentences separated by periods (e.g., "take lamp. go north").
    /// </summary>
    /// <param name="playerInput">The text typed by the adventurer</param>
    /// <returns>The output which we need to display to the adventurer</returns>
    public async Task<string?> GetResponse(string? playerInput)
    {
        // Engine-wide safety net (issue #271): no matter what throws deep in turn processing, the
        // player must never see a raw HTTP 500 / empty body. Every turn entry point funnels through
        // GetResponse — POST, the GET reconnect "look", and restoreGame — so this single wrap covers
        // them all across Zork, Planetfall, and EscapeRoom. Specific bugs that throw still get their
        // own root-cause fixes; this only guarantees the *next* unknown crash degrades into a
        // graceful, logged, in-character "oops" rather than breaking the transport to the client.
        try
        {
            // Once per top-level call, regardless of how many sub-sentences this input splits into
            // or whether any of them turn out to be "free" commands (issue #354) - see TurnSequence.
            Context.RequestSequence++;

            // Hand the narrator this game's recent turns BEFORE anything can generate. The history lives
            // on the saved Context, not on this engine: the web game builds a new engine per request, so
            // an engine-held history (the old _inputOutputs field) was always empty there, and the
            // narrator answered e.g. a "no" with no idea what question it was answering.
            GenerationClient.LastFiveInputOutputs = Context.RecentTurns.ToList();

            _turn = new TurnState(playerInput);

            // Check for multi-sentence input
            var sentences = SentenceSplitter.Split(playerInput);

            if (sentences.Count == 0)
            {
                // Empty input (like "...") - treat as empty command
                return await ProcessSingleSentence(null);
            }

            if (sentences.Count > 1)
            {
                return await ProcessMultipleSentences(sentences);
            }

            // Single sentence processing
            return await ProcessSingleSentence(playerInput);
        }
        catch (Exception ex)
        {
            // Intentionally broad — this deliberately includes OperationCanceledException /
            // TaskCanceledException, which is also how HttpClient timeouts (e.g. the OpenAI
            // generation call) surface. Those are genuine "something went wrong deep in the engine"
            // failures that must degrade gracefully. GetResponse has no CancellationToken to tell a
            // real client-cancel apart from a timeout, so filtering cancellation out here would let
            // timeouts regress straight back into the HTTP 500s this net exists to prevent.
            return await HandleUnexpectedEngineError(ex);
        }
    }

    /// <summary>
    ///     Converts an unhandled turn-processing exception into a graceful, in-character narrator
    ///     "oops" response (issue #271). The exception is logged loudly — via the engine logger and,
    ///     best-effort, to CloudWatch with the turn correlation id — so the underlying bug is still
    ///     discoverable; the safety net must never <em>hide</em> a bug. The player gets a normal-shaped
    ///     200 turn response and can keep playing.
    /// </summary>
    private async Task<string> HandleUnexpectedEngineError(Exception ex)
    {
        // Abandon any half-finished stateful interaction (disambiguation, save/quit confirmation,
        // "it" clarification). A crash can occur *after* the question was armed but before
        // the turn completed; if we leave it set, the NEXT turn's input is fed into that orphaned
        // processor instead of being parsed normally — soft-locking the player in a long-lived engine
        // (e.g. console runtime). Clearing it — and its persisted descriptors (issue #472), so the
        // orphaned prompt cannot be rehydrated on a later request either — keeps the "player can keep
        // playing" guarantee (issue #271).
        _pendingQuestion.Clear();

        // Set before either log is written so both this turn's explicit error entry AND the ordinary
        // entry SafePostProcess writes below agree on how the turn ended (issue #578). Whatever
        // branch was mid-flight when the exception was thrown never got to finish, so its own
        // classification would be a lie.
        _turn.TerminalPath = TurnTerminalPath.EngineError;

        _logger?.LogError(ex,
            "Unhandled exception during turn processing for input '{Input}'. TurnCorrelationId: {TurnCorrelationId}",
            _turn.Command, _turnCorrelationId);

        // Best-effort structured log with the turn correlation id so the swallowed exception stays
        // discoverable. Logging must never be allowed to defeat the safety net it supports.
        try
        {
            _turnLogger?.WriteLogEvents(new TurnLog
            {
                SessionId = Context.TurnLogSessionId,
                Location = Context.CurrentLocation.Name,
                Score = Context.Score,
                Moves = Context.Moves,
                Input = _turn.Command ?? string.Empty,
                Response = $"ENGINE ERROR ({_turnCorrelationId}): {ex}",
                ParsedIntent = _turn.ParsedIntent,
                TerminalPath = _turn.TerminalPath
            });
        }
        catch (Exception loggingEx)
        {
            _logger?.LogError(loggingEx, "Failed to write engine-error turn log.");
        }

        // Prefer an AI-generated, in-character acknowledgement (consistent with the engine's other
        // deflection narration). Only fall back to the canned sentence when the narrator itself is
        // unavailable — i.e. generation is disabled, or the AI client is the very thing that failed.
        if (!NoGeneratedResponses)
        {
            try
            {
                var narration = await GenerationClient.GenerateNarration(
                    new EngineErrorRequest(), Context.SystemPromptAddendum);

                if (!string.IsNullOrWhiteSpace(narration))
                    return SafePostProcess(narration);
            }
            catch (Exception generationEx)
            {
                _logger?.LogError(generationEx,
                    "Engine-error narration generation itself failed; using static fallback.");
            }
        }

        return SafePostProcess(EngineErrorFallbackMessage);
    }

    /// <summary>
    ///     Runs the normal <see cref="PostProcessing" /> pipeline but, as the safety net's last line of
    ///     defense, guarantees a non-empty 200 body even if post-processing itself throws.
    /// </summary>
    private string SafePostProcess(string message)
    {
        try
        {
            return PostProcessing(message);
        }
        catch (Exception postEx)
        {
            _logger?.LogError(postEx, "Post-processing failed inside the engine-error safety net.");
            return message + Environment.NewLine;
        }
    }

    /// <summary>
    ///     Processes multiple sentences sequentially, maintaining game state between each command.
    /// </summary>
    private async Task<string> ProcessMultipleSentences(List<string> sentences)
    {
        var responses = new List<string>();

        foreach (var sentence in sentences)
        {
            _logger?.LogDebug($"Processing sentence: {sentence}");

            var response = await ProcessSingleSentence(sentence);

            if (!string.IsNullOrWhiteSpace(response))
            {
                responses.Add(response.TrimEnd());
            }

            // Check if a processor needs user input (like save, quit, disambiguation)
            if (!_pendingQuestion.IsWaiting)
                continue;

            _logger?.LogDebug($"Processor in progress ({_pendingQuestion.Name}) - stopping multi-sentence processing");
            break;
        }

        return string.Join(Environment.NewLine + Environment.NewLine, responses);
    }

    /// <summary>
    ///     Processes a single sentence/command: the turn's steps run in order until one of them ends the turn.
    /// </summary>
    private async Task<string?> ProcessSingleSentence(string? playerInput)
    {
        // Each sentence of a multi-sentence input gets its own state, so it writes its own TurnLog
        // (issue #578) and carries nothing over from the sentence before.
        var turn = _turn = new TurnState(playerInput);

        foreach (var step in _turnSteps)
        {
            var result = await step.Run(turn);
            if (result is null)
                continue;

            return result.CountsAsTurn
                ? await ProcessActorsAndContextEndOfTurn(turn.ContextPrepend, result.Message,
                    result.SkipSurvivalClock)
                : PostProcessing(result.Message!);
        }

        throw new InvalidOperationException("The last turn step always ends the turn.");
    }

    /// <summary>
    ///     The steps of a turn, in the order they run. This list is the one place that states the order; each
    ///     step's own comment says why it sits where it does. A step that returns nothing passes the input on.
    /// </summary>
    private ITurnStep[] BuildTurnSteps()
    {
        var againProcessor = new AgainProcessor();
        var globalCommands = new GlobalCommandRunner(this, _pendingQuestion);

        return
        [
            // Not turns: nothing below this block has happened yet, and actors do not act.
            new PendingQuestionStep(_pendingQuestion),
            new EmptyInputStep(this),
            new LookRewriteStep(),
            new StartingRoomStep(this),
            new SystemCommandStep(this, globalCommands),
            new ContextOverrideStep(this),

            // The turn begins. From here a step that answers normally counts as a turn.
            new BeginTurnStep(this, againProcessor),
            new AgainStep(this, againProcessor),
            new PronounStep(this, _scopedPronouns),
            new RoomRawInputStep(this),
            new GlobalCommandStep(this, globalCommands),
            new ConversationStep(this, _conversationHandler),
            new UnclearPronounStep(this, new ItProcessor(), _pendingQuestion),
            new ParseAndDispatchStep(this, _itemProcessorFactory, _openAITakeAndDropListParser, _takeDropSelector,
                globalCommands, _pendingQuestion)
        ];
    }

    public IContext RestoreGame(string data)
    {
        var deserializeObject = JsonConvert.DeserializeObject<SavedGame<TContext>>(
            data,
            JsonSettings()
        );
        var allItems = deserializeObject?.AllItems ?? throw new ArgumentException();
        var allLocations = deserializeObject.AllLocations ?? throw new ArgumentException();

        Repository.Restore(allItems, allLocations);

        Context = deserializeObject.Context ?? throw new ArgumentException();
        Context.Engine = this;
        Context.Game = new TInfocomGame();
        GenerationClient.LastFiveInputOutputs = Context.RecentTurns.ToList();

        // Let the game repair a blob written by an older build, before anything reads the restored
        // state. Init() does not run again on restore, so a room whose starting items changed since the
        // save keeps the old ones forever otherwise. No-op by default.
        _gameInstance.AfterRestore(Context);

        // Migration safety net (issue #354 follow-up): a session saved before RequestSequence
        // existed deserializes it as the default 0. Left alone, the next WriteSessionStep call (a
        // DynamoDB sort key in ZorkOneController) would restart numbering from 1 and silently
        // overwrite that session's own early history rows. Seeding from Moves is a best-effort
        // heuristic, not a perfect migration (Moves never counted free/system commands, even before
        // this fix, so it can undercount slightly) - but it's always at least close, and Moves == 0
        // only for a session that never wrote a row in the first place, so there's nothing to collide
        // with yet.
        if (Context.RequestSequence == 0 && Context.Moves > 0)
            Context.RequestSequence = Context.Moves;

        // Rebuild any pending "which one do you mean?" / "it"-clarification prompt that was armed on the
        // turn this state was saved (issue #472). The live processor lives only in an engine field, which
        // the stateless deployment does not serialize, so without this the next input — the player's
        // answer — would be parsed as a fresh command instead of resolving the prompt.
        _pendingQuestion.Rehydrate();

        return Context;
    }

    /// <summary>
    ///     Restarts the game after player death, preserving only the death counter.
    ///     Uses the same code path as starting a fresh game to ensure complete state reset.
    /// </summary>
    /// <param name="deathCount">The death counter to preserve across restarts.</param>
    private void RestartAfterDeath(int deathCount)
    {
        _logger?.LogInformation($"Restarting game after death #{deathCount}");

        // The turn history and log id belong to the play session, not to one life: keep them, as the
        // engine-held fields they replaced were kept.
        var recentTurns = Context.RecentTurns;
        var turnLogSessionId = Context.TurnLogSessionId;

        // Reset repository (clears all items/locations)
        Repository.Reset();

        // Create fresh game instance and context
        _gameInstance = new TInfocomGame();
        Context = new TContext
        {
            Engine = this,
            Game = _gameInstance,
            Verbosity = Verbosity.Brief
        };

        // Re-initialize location and game
        Context.CurrentLocation.Init();
        Context.Init();
        _gameInstance.Init(Context);

        // Restore cross-death state via virtual method (game-agnostic)
        Context.SetDeathCount(deathCount);
        Context.RecentTurns = recentTurns;
        Context.TurnLogSessionId = turnLogSessionId;
    }

    /// <summary>
    /// Saves the current game state, including game context and other relevant metadata,
    /// and returns it as a serialized JSON string.
    /// </summary>
    /// <returns>
    /// A JSON string representing the serialized state of the game, including type
    /// and reference metadata for restoration purposes.
    /// </returns>
    public string SaveGame()
    {
        var savedGame = Repository.Save<TContext>();
        savedGame.Context = Context;
        return JsonConvert.SerializeObject(savedGame, JsonSettings());
    }

    public async Task<string> GenerateSaveGameNarration()
    {
        // Ask the context if it wants to provide a custom save game request (e.g., Floyd in Planetfall)
        // If not, use the default AfterSaveGameRequest
        var saveRequest = Context.GetSaveGameRequest(LocationDescription)
                          ?? new AfterSaveGameRequest(LocationDescription);

        return await GenerationClient.GenerateNarration(saveRequest, string.Empty);
    }

    public async Task InitializeEngine()
    {
        // The narrator's system prompt is required for play, so it is applied first and in its own
        // try. It used to share one try/catch with the telemetry setup below, which meant any
        // CloudWatch hiccup - or a typo in the endpoint variables - skipped it and left the narrator
        // running promptless for the rest of the session, signalled only by a stack trace on stdout.
        try
        {
            GenerationClient.SystemPrompt = await _secretsManager.GetSecret(
                _gameInstance.SystemPromptSecretKey
            );
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }

        // Self-hosted play (issue #383) has no AWS, so skip logger creation entirely rather than
        // letting the SDK spin through credential/network retries. The decision is injected, never
        // read from the environment here - see CloudLoggingEnabled.
        if (!CloudLoggingEnabled)
            return;

        try
        {
            _turnLogger =
                await CloudWatchLoggerFactory.Get<TurnLog>(_gameInstance.GameName, "Turns", _turnCorrelationId);

            GenerationClient.TurnCorrelationId = _turnCorrelationId;
            GenerationClient.CloudWatchLogger =
                await CloudWatchLoggerFactory.Get<GenerationLog>(_gameInstance.GameName, "ResponseGeneration",
                    _turnCorrelationId);

            _parser.TurnCorrelationId = _turnCorrelationId;
            _parser.Logger =
                await CloudWatchLoggerFactory.Get<GenerationLog>(_gameInstance.GameName, "InputParsing",
                    _turnCorrelationId);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }
    }

    private string FormatResult(string? contextPrepend, string? mainBody, string? actorResult, string? contextAppend)
    {
        var sb = new StringBuilder();

        if (!string.IsNullOrEmpty(contextPrepend))
            sb.AppendLine(contextPrepend.TrimEnd());

        if (!string.IsNullOrEmpty(mainBody))
            sb.AppendLine(mainBody.TrimEnd());

        if (!string.IsNullOrEmpty(actorResult))
            sb.AppendLine("\n" + actorResult.TrimEnd());

        if (!string.IsNullOrEmpty(contextAppend))
            sb.AppendLine("\n" + contextAppend.TrimEnd());

        return sb.ToString();
    }

    private async Task<string> ProcessActorsAndContextEndOfTurn(string? contextPrepend, string? turnResult,
        bool isFreeCommand = false)
    {
        // Check if player died during the turn (e.g., from location hazards, items, etc.)
        if (Context.PendingDeath is not null)
        {
            var deathResult = Context.PendingDeath;
            // Include any context and turn result before the death message (e.g., "The door opens.")
            // The death message is already in turnResult since it was returned from the interaction
            var preDeathOutput = FormatResult(contextPrepend, turnResult, null, null);
            RestartAfterDeath(deathResult.DeathCount);
            return PostProcessing(preDeathOutput + "\n" + Context.CurrentLocation.GetDescription(Context));
        }

        // Skip actor processing when disambiguation question is being asked
        // The player hasn't completed a real action yet - just asking for clarification
        // Note: When disambiguation is resolved (player answers), the clarified command IS a real action
        var actors = _pendingQuestion.IsWhichOne
            ? string.Empty
            : await ProcessActors();

        // Check if player died during actor processing (e.g., Bio Lock mutations)
        if (Context.PendingDeath is not null)
        {
            var deathResult = Context.PendingDeath;
            // The death message is already included in actors output (from BioLockStateMachineManager etc.)
            // We just need to format everything before death, restart, and append the new location
            var preDeathOutput = FormatResult(contextPrepend, turnResult, actors, null);
            RestartAfterDeath(deathResult.DeathCount);
            return PostProcessing(preDeathOutput + "\n" + Context.CurrentLocation.GetDescription(Context));
        }

        // Free commands (issue #354) skip end-of-turn survival-clock processing (e.g. Planetfall's
        // Chronometer tick) - actors above still ran, so the world keeps moving, but the player's own
        // status check doesn't itself consume survival-clock time.
        var contextAppend = isFreeCommand ? null : Context.ProcessEndOfTurn();
        return PostProcessing(FormatResult(contextPrepend, turnResult, actors, contextAppend));
    }

    private string PostProcessing(string finalResult)
    {
        _logger?.LogDebug($"Items in inventory: {Context.LogItems()}");
        _logger?.LogDebug($"Items in location: {Context.CurrentLocation.LogItems()}");
        _logger?.LogDebug($"Moves: {Context.Moves}");

        if (!string.IsNullOrEmpty(_turn.Command))
            _turnLogger?.WriteLogEvents(new TurnLog
            {
                SessionId = Context.TurnLogSessionId,
                Location = Context.CurrentLocation.Name,
                Score = Context.Score,
                Moves = Context.Moves,
                Input = _turn.Command,
                Response = finalResult.Trim(),
                ParsedIntent = _turn.ParsedIntent,
                TerminalPath = _turn.TerminalPath
            });

        if (!string.IsNullOrEmpty(finalResult))
        {
            Context.RecentTurns.Add((_turn.Command!, finalResult, _lastResponseWasGenerated));
            // Five turns, like the narrator prompt says; this list is saved with every web session.
            if (Context.RecentTurns.Count > MaxRecentTurns)
                Context.RecentTurns.RemoveRange(0, Context.RecentTurns.Count - MaxRecentTurns);
            GenerationClient.LastFiveInputOutputs = Context.RecentTurns.ToList();
        }

        _lastResponseWasGenerated = false;

        // Store response for pronoun resolution
        var trimmedResult = finalResult.TrimEnd();
        if (!string.IsNullOrWhiteSpace(trimmedResult))
            Context.LastResponse = trimmedResult;

        return trimmedResult + Environment.NewLine;
    }

    private async Task<string> ProcessActors()
    {
        var actorResults = string.Empty;
        foreach (var actor in Context.Actors.ToList())
        {
            _logger?.LogDebug($"Processing actor: {actor.GetType()}");
            var task = await actor.Act(Context, GenerationClient);
            actorResults += $"{task} ";

            // Stop processing actors if death occurred - subsequent actors should not run
            if (Context.PendingDeath is not null)
            {
                _logger?.LogDebug("Death occurred during actor processing, stopping remaining actors");
                break;
            }
        }

        return actorResults.Trim();
    }

    private static JsonSerializerSettings JsonSettings()
    {
        return new JsonSerializerSettings
        {
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
            TypeNameHandling = TypeNameHandling.All,
            PreserveReferencesHandling = PreserveReferencesHandling.Objects,
            ContractResolver = new DoNotSerializeReadOnlyPropertiesResolver(),
            ConstructorHandling = ConstructorHandling.AllowNonPublicDefaultConstructor,
            // Replace collections during deserialization instead of adding to them.
            // This prevents items from accumulating in Items lists across session restores.
            ObjectCreationHandling = ObjectCreationHandling.Replace
        };
    }
}

/// <summary>
/// A custom resolver used to modify the serialization behavior of JSON objects
/// to exclude read-only properties. Extends <see cref="DefaultContractResolver" />
/// and provides a mechanism to exclude non-writable properties from being serialized.
/// </summary>
/// <remarks>
/// This class is useful for scenarios where serialization of read-only properties
/// is not desired, such as when saving the state of objects or generating JSON
/// responses to ensure only editable or writable properties are included.
/// This is achieved by overriding the <see cref="CreateProperty" /> method and adjusting
/// the serialization behavior based on property writability.
/// </remarks>
public class DoNotSerializeReadOnlyPropertiesResolver : DefaultContractResolver
{
    protected override JsonProperty CreateProperty(
        MemberInfo member,
        MemberSerialization memberSerialization
        )
    {
        var property = base.CreateProperty(member, memberSerialization);

        if (!property.Writable) property.ShouldSerialize = _ => false;

        return property;
    }
}