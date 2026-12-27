using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IntegrationTests.Evals;

/// <summary>How a case ended, before a known failure is turned into a warning.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CaseOutcome>))]
public enum CaseOutcome
{
    Passed,
    Failed,
    Skipped,

    /// <summary>The budget refused one of its calls, so it proved nothing either way.</summary>
    OverBudget
}

/// <summary>One case of one fixture in this run.</summary>
public sealed record CaseResult(string Suite, string Case, CaseOutcome Outcome, bool KnownFailure, double Ms,
    IReadOnlyDictionary<string, int> Calls, long InputTokens, long OutputTokens,
    IReadOnlyDictionary<string, double>? Scores, string? Message);

/// <summary>What the recorder should do with a finished test's result.</summary>
public enum CaseAction
{
    Keep,

    /// <summary>It failed, and the baseline says it does: report a warning, not a failure.</summary>
    WarnKnownFailure,

    /// <summary>The budget stopped it: report it as not run.</summary>
    SkipOverBudget
}

/// <summary>A fixture's results in this run, against its baseline.</summary>
/// <param name="Verdict">
///     <c>ok</c>; <c>regressed</c> (more new failures than the fixture's tolerance); <c>incomplete</c> (the
///     budget stopped some cases); <c>no baseline</c> (nothing to compare with yet).
/// </param>
public sealed record SuiteReport(string Suite, EvalTier? Tier, int Ran, int Passed, IReadOnlyList<string> Failed,
    IReadOnlyList<string> NewFailures, IReadOnlyList<string> KnownFailures, IReadOnlyList<string> Fixed,
    int Skipped, int OverBudget, double? BaselinePassRate, IReadOnlyDictionary<string, double> Scores,
    IReadOnlyDictionary<string, double>? BaselineScores, string Verdict)
{
    public double PassRate => Ran == 0 ? 1 : (double)Passed / Ran;
}

/// <summary>Everything a run leaves behind: saved as JSON, and the source of the next baseline.</summary>
public sealed record RunReport(string StartedUtc, IReadOnlyDictionary<string, string> Models,
    IReadOnlyDictionary<string, ProviderUsage> Usage, IReadOnlyList<SuiteReport> Suites,
    IReadOnlyList<CaseResult> Cases)
{
    /// <summary><c>regressed</c> if any fixture is, else <c>incomplete</c> if any is, else <c>ok</c>.</summary>
    public string Verdict =>
        Suites.Any(s => s.Verdict == "regressed") ? "regressed"
        : Suites.Any(s => s.Verdict == "incomplete") ? "incomplete"
        : "ok";
}

/// <summary>
///     One test run's bookkeeping: what each case spent and how it ended, and how each fixture compares with
///     its baseline. <see cref="EvalRecorderAttribute" /> feeds it from NUnit; nothing here knows about NUnit,
///     so the rules are tested with made-up results.
/// </summary>
/// <param name="budget">The run's spending cap.</param>
/// <param name="catalog">The live fixtures, by class name.</param>
/// <param name="baseline">Finds a fixture's baseline, or null when it has none.</param>
public sealed class EvalSession(EvalBudget budget, IReadOnlyDictionary<string, EvalSuite> catalog,
    Func<string, EvalBaseline?> baseline)
{
    private readonly object _lock = new();
    private readonly List<CaseResult> _cases = [];
    private readonly Dictionary<string, EvalBaseline?> _baselines = new();
    private readonly Dictionary<string, Dictionary<string, double>> _scores = new();
    private readonly string _started = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

    public EvalBudget Budget => budget;

    /// <summary>Whether any live case ran, and so whether there is anything worth saving.</summary>
    public bool RanLiveCases
    {
        get
        {
            lock (_lock) return _cases.Any(c => c.Calls.Count > 0 || c.Outcome == CaseOutcome.OverBudget);
        }
    }

    /// <summary>
    ///     Why the case should not start, or null. Once a provider has refused a call, every later case of a
    ///     fixture that uses it would only fail for want of an answer, so it is skipped instead.
    /// </summary>
    public string? ReasonToSkip(string suite)
    {
        if (!catalog.TryGetValue(suite, out var entry))
            return null;

        var spent = budget.SpentAmong(entry.Calls.Keys);
        return spent is null ? null : EvalBudget.RefusalMessage(spent, budget.Usage()[spent].Cap);
    }

    /// <summary>Records an advisory number for the running case, such as a judge's probability.</summary>
    public void Score(string testId, string name, double value)
    {
        lock (_lock)
        {
            if (!_scores.TryGetValue(testId, out var scores))
                _scores[testId] = scores = new Dictionary<string, double>();
            scores[name] = value;
        }
    }

    /// <summary>Records how a case ended and says what to report for it.</summary>
    public CaseAction Finish(string testId, string suite, string name, bool passed, bool skipped, double ms,
        string? message)
    {
        var usage = budget.Take(testId);
        lock (_lock)
        {
            _scores.Remove(testId, out var scores);

            var outcome = usage.RefusedProviders.Count > 0 ? CaseOutcome.OverBudget
                : skipped ? CaseOutcome.Skipped
                : passed ? CaseOutcome.Passed
                : CaseOutcome.Failed;
            var known = outcome == CaseOutcome.Failed && Baseline(suite)?.Failures.ContainsKey(name) == true;

            _cases.Add(new CaseResult(suite, name, outcome, known, Math.Round(ms), usage.Calls, usage.InputTokens,
                usage.OutputTokens, scores, outcome is CaseOutcome.Passed ? null : Shorten(message)));

            return outcome == CaseOutcome.OverBudget ? CaseAction.SkipOverBudget
                : known ? CaseAction.WarnKnownFailure
                : CaseAction.Keep;
        }
    }

    public RunReport Report(IReadOnlyDictionary<string, string> models)
    {
        lock (_lock)
        {
            var suites = _cases.GroupBy(c => c.Suite).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => Summarize(g.Key, g.ToList())).ToList();
            return new RunReport(_started, models, budget.Usage(), suites,
                _cases.OrderBy(c => c.Suite, StringComparer.Ordinal).ThenBy(c => c.Case, StringComparer.Ordinal).ToList());
        }
    }

    private SuiteReport Summarize(string suite, List<CaseResult> cases)
    {
        var accepted = Baseline(suite);
        var entry = catalog.GetValueOrDefault(suite);
        var ran = cases.Where(c => c.Outcome is CaseOutcome.Passed or CaseOutcome.Failed).ToList();
        var failed = Names(ran.Where(c => c.Outcome == CaseOutcome.Failed));
        var known = Names(ran.Where(c => c.KnownFailure));
        var fresh = failed.Except(known).ToList();
        var passed = ran.Where(c => c.Outcome == CaseOutcome.Passed).Select(c => c.Case).ToHashSet();
        var nowPassing = accepted is null ? [] : accepted.Failures.Keys.Where(passed.Contains).Order(StringComparer.Ordinal).ToList();
        var overBudget = cases.Count(c => c.Outcome == CaseOutcome.OverBudget);

        var scores = cases.Where(c => c.Scores is not null).SelectMany(c => c.Scores!)
            .GroupBy(s => s.Key).ToDictionary(g => g.Key, g => Math.Round(g.Average(s => s.Value), 3));

        var verdict = fresh.Count > (entry?.Tolerance ?? 0) ? "regressed"
            : overBudget > 0 ? "incomplete"
            : accepted is null ? "no baseline"
            : "ok";

        return new SuiteReport(suite, entry?.Tier, ran.Count, passed.Count, failed, fresh, known, nowPassing,
            cases.Count(c => c.Outcome == CaseOutcome.Skipped), overBudget, accepted?.PassRate, scores,
            accepted?.Scores, verdict);

        static List<string> Names(IEnumerable<CaseResult> results) =>
            results.Select(c => c.Case).Distinct().Order(StringComparer.Ordinal).ToList();
    }

    private EvalBaseline? Baseline(string suite) =>
        _baselines.TryGetValue(suite, out var found) ? found : _baselines[suite] = baseline(suite);

    private static string? Shorten(string? message) =>
        message is { Length: > 600 } ? message[..600] + "..." : message;

    /// <summary>The table printed at the end of a run.</summary>
    public static string Describe(RunReport report)
    {
        var text = new StringBuilder();
        text.AppendLine("EVAL RESULTS");
        foreach (var suite in report.Suites)
        {
            var was = suite.BaselinePassRate is { } rate ? $", baseline {rate:P1}" : "";
            text.AppendLine($"  {suite.Suite}: {suite.Verdict.ToUpperInvariant()}  {suite.Passed}/{suite.Ran} passed ({suite.PassRate:P1}{was})" +
                            (suite.OverBudget > 0 ? $", {suite.OverBudget} stopped by the budget" : "") +
                            (suite.Skipped > 0 ? $", {suite.Skipped} skipped" : ""));
            foreach (var name in suite.NewFailures) text.AppendLine($"      new failure: {name}");
            foreach (var name in suite.Fixed) text.AppendLine($"      now passing: {name}");
            if (suite.KnownFailures.Count > 0) text.AppendLine($"      known failures: {suite.KnownFailures.Count}");
            foreach (var (name, value) in suite.Scores.OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                var before = suite.BaselineScores?.TryGetValue(name, out var mean) == true ? $" (baseline {mean:0.00})" : "";
                text.AppendLine($"      score {name}: {value:0.00}{before}");
            }
        }

        text.AppendLine("  calls:");
        foreach (var (provider, usage) in report.Usage.Where(u => u.Value.Calls > 0 || u.Value.Refused > 0))
            text.AppendLine($"      {provider}: {usage.Calls}" + (usage.Cap >= 0 ? $" of {usage.Cap} allowed" : "") +
                            (usage.Refused > 0 ? $", {usage.Refused} refused" : "") +
                            (usage.InputTokens + usage.OutputTokens > 0
                                ? $", {usage.InputTokens:N0} tokens in, {usage.OutputTokens:N0} out"
                                : ""));
        text.Append($"  overall: {report.Verdict.ToUpperInvariant()}");
        return text.ToString();
    }

    public static string ToJson(RunReport report) => JsonSerializer.Serialize(new
    {
        report.StartedUtc, report.Verdict, report.Models, report.Usage, report.Suites, report.Cases
    }, EvalCatalog.Json);
}
