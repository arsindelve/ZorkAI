using System.Text.Json;
using System.Text.Json.Serialization;

namespace IntegrationTests.Evals;

/// <summary>What a live fixture is for, which decides when it is worth paying to run it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EvalTier>))]
public enum EvalTier
{
    /// <summary>A handful of calls that prove each provider and pinned model still answers.</summary>
    Smoke,

    /// <summary>Graded cases: the result is a pass rate, compared with a saved baseline.</summary>
    Eval,

    /// <summary>Output printed for a person to read. Checked only for what is plainly broken.</summary>
    Sample,

    /// <summary>A tool that writes a file for review, or a check of AWS itself. Never part of a suite run.</summary>
    Tool
}

/// <summary>One live fixture: see <c>Evals/catalog.json</c>.</summary>
/// <param name="Tier">What the fixture is for.</param>
/// <param name="What">One line on what it measures.</param>
/// <param name="Calls">Roughly how many calls one case makes to each provider. An estimate, for the plan only.</param>
/// <param name="Tolerance">How many failures that are not in the baseline the fixture may have and still be OK.</param>
/// <param name="Needs">What it needs besides keys, such as the AWS profile.</param>
/// <param name="Filter">
///     A <c>dotnet test --filter</c> that selects the fixture, for one the test adapter will not select by
///     class name. <c>scripts/eval.cs</c> runs such a fixture in a test run of its own.
/// </param>
public sealed record EvalSuite(EvalTier Tier, string What, IReadOnlyDictionary<string, double> Calls,
    int Tolerance = 0, string? Needs = null, string? Filter = null);

/// <summary>
///     Every live fixture in this project, by class name. The budget, the saved results and
///     <c>scripts/eval.cs</c> all read it, and <c>EvalCatalogTests</c> fails when an <c>[Explicit]</c> fixture
///     is missing from it, so a new one cannot be added without saying what it costs.
/// </summary>
public static class EvalCatalog
{
    public const string FileName = "catalog.json";

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly Lazy<IReadOnlyDictionary<string, EvalSuite>> Loaded = new(() =>
        Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Evals", FileName))));

    /// <summary>The catalog copied next to the test assembly.</summary>
    public static IReadOnlyDictionary<string, EvalSuite> Suites => Loaded.Value;

    public static IReadOnlyDictionary<string, EvalSuite> Parse(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, EvalSuite>>(json, Json)
        ?? throw new JsonException("The eval catalog is empty.");
}
