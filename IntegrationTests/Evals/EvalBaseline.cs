using System.Text.Json;

namespace IntegrationTests.Evals;

/// <summary>
///     What a fixture did the last times it was run and accepted: how many cases it has, and which of them
///     failed, in how many of the runs. A case listed here is a known failure: when it fails again it is a
///     warning, and anything that fails without being listed is new. Saved in <c>Evals/Baselines</c>, one file
///     per fixture, so a model or prompt change shows up as a diff.
/// </summary>
/// <param name="Suite">The fixture's class name.</param>
/// <param name="Runs">How many runs are added up in <paramref name="Failures" />.</param>
/// <param name="Cases">How many cases a full run has.</param>
/// <param name="Failures">Each case that has failed, with the number of runs it failed in.</param>
/// <param name="Scores">The mean of each advisory score (see <see cref="Eval.Score" />) over those runs.</param>
/// <param name="Models">The models in effect when it was last written.</param>
/// <param name="Updated">The UTC date it was last written.</param>
public sealed record EvalBaseline(string Suite, int Runs, int Cases, IReadOnlyDictionary<string, int> Failures,
    IReadOnlyDictionary<string, double>? Scores, IReadOnlyDictionary<string, string>? Models, string? Updated)
{
    /// <summary>The share of case runs that passed, from 0 to 1.</summary>
    public double PassRate => Runs == 0 || Cases == 0 ? 1 : 1 - (double)Failures.Values.Sum() / ((double)Runs * Cases);

    public static string PathFor(string directory, string suite) => Path.Combine(directory, suite + ".json");

    public static EvalBaseline? Load(string directory, string suite)
    {
        var path = PathFor(directory, suite);
        return File.Exists(path) ? JsonSerializer.Deserialize<EvalBaseline>(File.ReadAllText(path), EvalCatalog.Json) : null;
    }

    public void Save(string directory)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(PathFor(directory, Suite), JsonSerializer.Serialize(this, EvalCatalog.Json) + "\n");
    }

    /// <summary>This run alone, replacing whatever was accepted before.</summary>
    public static EvalBaseline From(SuiteReport report, IReadOnlyDictionary<string, string> models, string today) =>
        new(report.Suite, 1, report.Ran, Sorted(report.Failed.ToDictionary(c => c, _ => 1)),
            report.Scores.Count == 0 ? null : Sorted(report.Scores), Sorted(models), today);

    /// <summary>This run added to the runs already accepted, which is how a case that fails only sometimes gets listed.</summary>
    public EvalBaseline Add(SuiteReport report, IReadOnlyDictionary<string, string> models, string today)
    {
        var failures = Failures.ToDictionary(f => f.Key, f => f.Value);
        foreach (var failed in report.Failed)
            failures[failed] = failures.GetValueOrDefault(failed) + 1;

        var scores = (Scores ?? new Dictionary<string, double>()).ToDictionary(s => s.Key, s => s.Value);
        foreach (var (name, value) in report.Scores)
            scores[name] = scores.TryGetValue(name, out var mean) ? (mean * Runs + value) / (Runs + 1) : value;

        return new EvalBaseline(Suite, Runs + 1, Math.Max(Cases, report.Ran), Sorted(failures),
            scores.Count == 0 ? null : Sorted(scores), Sorted(models), today);
    }

    // Sorted, so the saved file only changes where the results did.
    private static IReadOnlyDictionary<string, T> Sorted<T>(IReadOnlyDictionary<string, T> values) =>
        new SortedDictionary<string, T>(values.ToDictionary(v => v.Key, v => v.Value), StringComparer.Ordinal);
}
