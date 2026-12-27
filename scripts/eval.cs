#:property PublishAot=false

// Plans and runs the live model evals in IntegrationTests, with a hard cap on what a run may spend.
// Nothing runs these on a schedule: every run is one a person started. From the repository root:
//
//   dotnet run scripts/eval.cs -- plan                       what each suite is and roughly what it calls
//   dotnet run scripts/eval.cs -- run smoke --max-openai 10 --max-jev 5
//   dotnet run scripts/eval.cs -- run ParserRealInputTests --max-openai 150
//   dotnet run scripts/eval.cs -- run evals --max-openai 1500 --max-jev 9000 --max-lambda 80 --baseline write
//
// A target is a fixture's class name or a tier: smoke, evals, samples. A provider you give no --max for is
// capped at zero, so a suite cannot quietly fall back to a paid model you did not allow. The cap counts
// real calls inside the test run (IntegrationTests/Evals/EvalBudget.cs); the numbers printed by "plan" are
// estimates from IntegrationTests/Evals/catalog.json. See IntegrationTests/Evals/README.md.
using System.Diagnostics;
using System.Text.Json;

string[] providers = ["openai", "jev", "lambda"];
const string Project = "IntegrationTests";
const string Assembly = "IntegrationTests/bin/Debug/net10.0/IntegrationTests.dll";

if (!File.Exists("Zork.sln"))
    return Fail("Run this from the repository root.");
if (args.Length == 0 || args[0] is not ("plan" or "run"))
    return Fail("Usage: dotnet run scripts/eval.cs -- plan | run <suite or tier>... --max-openai N [--max-jev N] " +
                "[--max-lambda N] [--baseline write|merge] [--allow-partial] [--out DIR]");

var targets = new List<string>();
var caps = new Dictionary<string, int>();
string? baseline = null, output = null;
var allowPartial = false;
for (var i = 1; i < args.Length; i++)
{
    var arg = args[i];
    if (arg == "--allow-partial") allowPartial = true;
    else if (arg == "--baseline" && i + 1 < args.Length) baseline = args[++i];
    else if (arg == "--out" && i + 1 < args.Length) output = args[++i];
    else if (arg.StartsWith("--max-") && providers.Contains(arg[6..]) && i + 1 < args.Length)
    {
        if (!int.TryParse(args[++i], out var cap) || cap < 0)
            return Fail($"{arg} needs a whole number of calls, zero or more.");
        caps[arg[6..]] = cap;
    }
    else if (arg.StartsWith('-')) return Fail($"Unknown option {arg}.");
    else targets.Add(arg);
}

if (baseline is not (null or "write" or "merge"))
    return Fail("--baseline must be write or merge.");

var catalog = JsonSerializer.Deserialize<Dictionary<string, Suite>>(
    File.ReadAllText("IntegrationTests/Evals/catalog.json"),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })!;

if (Run("dotnet", $"build {Project} -v q --nologo", quiet: true) != 0)
    return Fail("The build failed: run 'dotnet build IntegrationTests' to see why.");

// How many cases each fixture has, and its full class name, from the built assembly. No test runs.
var listing = Path.GetTempFileName();
Run("dotnet", $"vstest {Assembly} --ListFullyQualifiedTests --ListTestsTargetPath:{listing}", quiet: true);
var cases = new Dictionary<string, int>();
var classNames = new Dictionary<string, string>();
foreach (var line in File.ReadLines(listing))
foreach (var suite in catalog.Keys)
{
    var at = line.IndexOf($".{suite}.", StringComparison.Ordinal);
    if (at < 0) continue;
    cases[suite] = cases.GetValueOrDefault(suite) + 1;
    classNames[suite] = line[..at] + "." + suite;
    break;
}

File.Delete(listing);

var chosen = targets.Count == 0 && args[0] == "plan"
    ? catalog.Keys.ToList()
    : targets.SelectMany(t => t.ToLowerInvariant() switch
    {
        "smoke" => catalog.Where(s => s.Value.Tier == "smoke").Select(s => s.Key),
        "evals" or "eval" => catalog.Where(s => s.Value.Tier == "eval").Select(s => s.Key),
        "samples" or "sample" => catalog.Where(s => s.Value.Tier == "sample").Select(s => s.Key),
        _ => catalog.ContainsKey(t) ? [t] : []
    }).Distinct().ToList();

var unknown = targets.Where(t => !catalog.ContainsKey(t) &&
                                 t.ToLowerInvariant() is not ("smoke" or "evals" or "eval" or "samples" or "sample")).ToList();
if (unknown.Count > 0)
    return Fail($"Not a suite or a tier: {string.Join(", ", unknown)}. 'plan' lists them.");
if (chosen.Count == 0)
    return Fail("Name at least one suite or tier to run.");

var estimate = providers.ToDictionary(p => p, p => (int)Math.Ceiling(chosen.Sum(s =>
    cases.GetValueOrDefault(s) * catalog[s].Calls.GetValueOrDefault(p))));

Console.WriteLine($"{"suite",-34}{"tier",-8}{"cases",6}{"openai",8}{"jev",8}{"lambda",8}  needs");
foreach (var tier in new[] { "smoke", "eval", "sample", "tool" })
foreach (var suite in chosen.Where(s => catalog[s].Tier == tier).Order())
{
    var count = cases.GetValueOrDefault(suite);
    string Calls(string provider) => catalog[suite].Calls.TryGetValue(provider, out var each)
        ? Math.Ceiling(count * each).ToString("0")
        : "-";
    Console.WriteLine($"{suite,-34}{tier,-8}{count,6}{Calls("openai"),8}{Calls("jev"),8}{Calls("lambda"),8}  {catalog[suite].Needs}");
}

Console.WriteLine($"{"estimated calls",-48}{estimate["openai"],8}{estimate["jev"],8}{estimate["lambda"],8}");

if (args[0] == "plan")
{
    Console.WriteLine("\nEstimates only. A run is capped by counting real calls: see the header of scripts/eval.cs.");
    return 0;
}

if (chosen.Any(s => catalog[s].Tier == "tool"))
    return Fail("A tool is not part of a run: start it by name from the IDE or with dotnet test. See its class comment.");

// Every provider the suites use needs a cap someone typed. There is no default here on purpose.
var missing = providers.Where(p => estimate[p] > 0 && !caps.ContainsKey(p)).ToList();
if (missing.Count > 0)
    return Fail("Not started. Say how many calls this run may make: " +
                string.Join(" ", missing.Select(p => $"--max-{p} {estimate[p]}")) +
                "  (the numbers shown are the estimates above; yours may be lower with --allow-partial)");

var short_ = providers.Where(p => estimate[p] > caps.GetValueOrDefault(p)).ToList();
if (short_.Count > 0 && !allowPartial)
    return Fail("Not started. The cap is below the estimate for " +
                string.Join(", ", short_.Select(p => $"{p} ({caps.GetValueOrDefault(p)} < {estimate[p]})")) +
                ", so the run would stop part-way. Raise it, or add --allow-partial to run what fits.");

output ??= Path.Combine("IntegrationTests", "eval-results");
Directory.CreateDirectory(output);
var before = Directory.GetFiles(output, "eval-*.json").ToHashSet();

var environment = new Dictionary<string, string?>
{
    ["EVAL_MAX_OPENAI_CALLS"] = caps.GetValueOrDefault("openai").ToString(),
    ["EVAL_MAX_JEV_CALLS"] = caps.GetValueOrDefault("jev").ToString(),
    ["EVAL_MAX_LAMBDA_CALLS"] = caps.GetValueOrDefault("lambda").ToString(),
    ["EVAL_OUT"] = Path.GetFullPath(output),
    ["EVAL_BASELINE"] = baseline ?? ""
};

Console.WriteLine($"\nRunning with caps: openai {environment["EVAL_MAX_OPENAI_CALLS"]}, jev {environment["EVAL_MAX_JEV_CALLS"]}, " +
                  $"lambda {environment["EVAL_MAX_LAMBDA_CALLS"]}\n");

// One test run for the suites picked by class name, and one for each suite that has to be picked by a filter
// of its own (the test adapter will not select the pronoun corpus by class name).
var runs = new List<string>();
var byClass = chosen.Where(s => catalog[s].Filter is null && classNames.ContainsKey(s)).ToList();
if (byClass.Count > 0)
    runs.Add($"-- \"NUnit.Where={string.Join(" || ", byClass.Select(s => $"class == {classNames[s]}"))}\"");
runs.AddRange(chosen.Where(s => catalog[s].Filter is not null).Select(s => $"--filter \"{catalog[s].Filter}\""));

var testExit = 0;
foreach (var selection in runs)
    testExit = Math.Max(testExit, Run("dotnet", $"test {Project} --no-build --nologo {selection}", quiet: false, environment));

var results = Directory.GetFiles(output, "eval-*.json").Where(f => !before.Contains(f)).Order().ToList();
if (results.Count == 0)
{
    Console.WriteLine("No results were saved: no live case ran. Check the keys (OPEN_AI_KEY, TYPESAFE_API_KEY).");
    return testExit == 0 ? 3 : testExit;
}

var verdicts = results.Select(f => JsonDocument.Parse(File.ReadAllText(f)).RootElement.GetProperty("verdict").GetString()).ToList();
var verdict = verdicts.Contains("regressed") ? "regressed" : verdicts.Contains("incomplete") ? "incomplete" : "ok";
Console.WriteLine($"\nVerdict: {verdict}. Results: {string.Join(", ", results)}");
return verdict switch { "ok" => 0, "incomplete" => 2, _ => 1 };

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 64;
}

static int Run(string file, string arguments, bool quiet, Dictionary<string, string?>? environment = null)
{
    var start = new ProcessStartInfo(file, arguments) { RedirectStandardOutput = quiet, RedirectStandardError = quiet };
    foreach (var (name, value) in environment ?? [])
        start.Environment[name] = value;
    using var process = Process.Start(start)!;
    if (quiet)
    {
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
    }

    process.WaitForExit();
    return process.ExitCode;
}

record Suite(string Tier, string What, Dictionary<string, double> Calls, int Tolerance = 0, string? Needs = null,
    string? Filter = null);
