namespace ZorkAI.OpenAI;

/// <summary>
///     Every OpenAI model the game calls, in one place, and when OpenAI has said each one stops working.
/// </summary>
/// <remarks>
///     <para>
///     OpenAI retires models on announced dates (they email the organization owner and list them on
///     https://platform.openai.com/docs/deprecations). After that date every call to the model fails, and
///     the features built on it fall back silently: that is how Blather and the Ambassador went quiet
///     when gpt-4 retired. To stay ahead of it, add the date to <see cref="Retirements" /> when OpenAI
///     announces it. From <see cref="WarningDays" /> days before the date, the model-retirement CI check
///     (<c>scripts/check-model-retirement.cs</c>) fails on every push, pull request and its daily run,
///     naming each feature still on the model, until it is moved.
///     </para>
///     <para>
///     A model id appears nowhere else in production code: the CI check also fails on a model id
///     written anywhere but this file, so a new call cannot dodge the date check. Changing a model is a
///     behavior change - re-test the feature it drives.
///     </para>
/// </remarks>
public static class AiModels
{
    /// <summary>Generated narration: the narrator's voice for responses the engine has no fixed text for.</summary>
    public const string Narrator = "gpt-5.4";

    /// <summary>Turns free-form player input into an intent when the deterministic parser cannot.</summary>
    public const string CommandParser = "gpt-5.4";

    /// <summary>Splits "take the lamp and the sword" style commands into their items.</summary>
    public const string TakeAndDropParser = "gpt-5.4-mini";

    /// <summary>
    ///     The agentic fall-through narrator (issue #136): decides whether an unhandled action on a held
    ///     item drops or destroys it.
    /// </summary>
    public const string AgenticNarrator = "gpt-5.4-mini";

    /// <summary>Rewrites "take it" into "take lamp" from the recent transcript.</summary>
    public const string PronounResolver = "gpt-5.4-mini";

    /// <summary>Floyd's short in-character chatter (not his conversations, which go to the Floyd Lambda).</summary>
    public const string CompanionSpeech = "gpt-5.4-mini";

    /// <summary>The hint oracle; HINT_ORACLE_MODEL overrides it at run time.</summary>
    public const string HintOracle = "gpt-5.6-terra";

    /// <summary>
    ///     The id sent to a self-hosted, OpenAI-compatible server (LM Studio, Ollama...), which usually
    ///     ignores it and answers with whatever model is loaded; OPENAI_MODEL overrides it. Not in
    ///     <see cref="InUse" />: OpenAI never serves these calls, so its retirements do not apply.
    /// </summary>
    public const string SelfHostedDefault = "gpt-4o-mini";

    /// <summary>The model each OpenAI-served feature calls, by feature.</summary>
    public static IReadOnlyDictionary<string, string> InUse { get; } = new Dictionary<string, string>
    {
        ["narrator"] = Narrator,
        ["command parser"] = CommandParser,
        ["take/drop list parser"] = TakeAndDropParser,
        ["agentic narrator"] = AgenticNarrator,
        ["pronoun resolver"] = PronounResolver,
        ["companion speech"] = CompanionSpeech,
        ["hint oracle"] = HintOracle
    };

    /// <summary>
    ///     OpenAI's announced shutdown dates. gpt-4 is listed with the date the Floyd Lambda was found
    ///     failing on it; the real shutdown was no later than that.
    /// </summary>
    public static IReadOnlyDictionary<string, DateOnly> Retirements { get; } = new Dictionary<string, DateOnly>
    {
        ["gpt-4"] = new(2026, 12, 17),
        ["gpt-4o"] = new(2027, 1, 14),
        ["gpt-4o-mini"] = new(2027, 1, 14),
        ["gpt-4.1"] = new(2027, 1, 14),
        ["gpt-4.1-mini"] = new(2027, 1, 14)
    };

    /// <summary>How many days before a shutdown the CI check starts failing.</summary>
    public const int WarningDays = 30;

    /// <summary>
    ///     Each model in use that shuts down within <paramref name="days" /> of <paramref name="today" />,
    ///     or already has, ordered by feature.
    /// </summary>
    public static IReadOnlyList<(string Feature, string Model, DateOnly Shutdown)> RetiringWithin(
        DateOnly today, int days = WarningDays, IReadOnlyDictionary<string, string>? models = null)
    {
        var cutoff = today.AddDays(days);
        return (models ?? InUse)
            .Where(use => Retirements.TryGetValue(use.Value, out var shutdown) && shutdown <= cutoff)
            .Select(use => (use.Key, use.Value, Retirements[use.Value]))
            .OrderBy(due => due.Key, StringComparer.Ordinal)
            .ToList();
    }
}
