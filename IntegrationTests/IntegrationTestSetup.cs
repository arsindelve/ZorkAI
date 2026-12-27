using GameEngine.Item.ItemProcessor;
using GameEngine.Pronouns;
using ChatLambda;
using IntegrationTests.Evals;
using NUnit.Framework;
using NUnit.Framework.Internal;
using ZorkAI.Jev;
using ZorkAI.OpenAI;

// No namespace == applies to the entire IntegrationTests assembly, once, before any test.
// Centralizes what the live tests need, so individual fixtures don't each have to locate it:
//   - AWS_PROFILE=delve  -> all ZorkAI infra (Floyd lambda, ZorkStack, DynamoDb) lives in
//     the "delve" account; without this the SDK falls back to the wrong default account.
//     Left alone when the environment already says which credentials to use.
//   - the secrets file   -> OPEN_AI_KEY and other API keys, loaded into the environment. EVAL_ENV_FILE
//     names it; otherwise ~/Dropbox/env. Then a .env at the repository root, if there is one.
//   - the call budget    -> every paid model call is counted and capped (see Evals/README.md).
[SetUpFixture]
public class IntegrationTestSetup
{
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AWS_PROFILE")) &&
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID")))
            Environment.SetEnvironmentVariable("AWS_PROFILE", "delve");

        var envFile = Environment.GetEnvironmentVariable("EVAL_ENV_FILE") is { Length: > 0 } chosen
            ? chosen
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Dropbox", "env");

        // NoClobber: what the caller set (a key, a cap from scripts/eval.cs) wins over the file.
        if (File.Exists(envFile))
            Env.NoClobber().Load(envFile);

        // A .env at the repository root, for keys kept with the checkout. Fixtures used to look for it
        // themselves, two of them at a path on one laptop.
        if (EvalPaths.RepositoryRoot is { } root && File.Exists(Path.Combine(root, ".env")))
            Env.NoClobber().Load(Path.Combine(root, ".env"));

        // Before any test can make a call. A cap that cannot be read stops the run here.
        var budget = EvalBudget.FromEnvironment(Environment.GetEnvironmentVariable,
            () => TestExecutionContext.CurrentContext.CurrentTest is { IsSuite: false } test ? test.Id : null);
        AiCallMeter.Current = budget;
        Eval.Session = new EvalSession(budget, EvalCatalog.Suites,
            suite => EvalPaths.Baselines is { } directory ? EvalBaseline.Load(directory, suite) : null);
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        AiCallMeter.Current = null;
        if (Eval.Session is not { RanLiveCases: true } session)
            return;

        var report = session.Report(ModelsInEffect());
        TestContext.Progress.WriteLine(EvalSession.Describe(report));

        if (EvalPaths.Results is { } results)
        {
            Directory.CreateDirectory(results);
            var path = Path.Combine(results, $"eval-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.json");
            File.WriteAllText(path, EvalSession.ToJson(report) + "\n");
            TestContext.Progress.WriteLine($"  saved: {path}");
        }

        foreach (var line in UpdateBaselines(report, Environment.GetEnvironmentVariable("EVAL_BASELINE"),
                     EvalPaths.Baselines, DateTime.UtcNow.ToString("yyyy-MM-dd")))
            TestContext.Progress.WriteLine("  " + line);
    }

    /// <summary>
    ///     With <c>EVAL_BASELINE=write</c>, each fixture's results become its baseline; with <c>merge</c> they are
    ///     added to it. A fixture the budget cut short, or one that ran fewer cases than its baseline has, is
    ///     left alone: a partial run must not be taken for the whole.
    /// </summary>
    internal static IEnumerable<string> UpdateBaselines(RunReport report, string? mode, string? directory, string today)
    {
        if (string.IsNullOrWhiteSpace(mode))
            yield break;
        if (mode is not ("write" or "merge"))
            throw new InvalidOperationException($"EVAL_BASELINE is '{mode}'. It must be 'write' or 'merge'.");
        if (directory is null)
        {
            yield return "baselines not updated: the repository was not found";
            yield break;
        }

        foreach (var suite in report.Suites.Where(s => s.Tier is EvalTier.Eval or EvalTier.Sample))
        {
            var existing = EvalBaseline.Load(directory, suite.Suite);
            if (suite.OverBudget > 0 || suite.Ran == 0)
            {
                yield return $"baseline for {suite.Suite} not updated: the run was incomplete";
                continue;
            }

            if (existing is not null && suite.Ran < existing.Cases)
            {
                yield return $"baseline for {suite.Suite} not updated: {suite.Ran} cases ran, it has {existing.Cases}";
                continue;
            }

            var updated = mode == "merge" && existing is not null
                ? existing.Add(suite, report.Models, today)
                : EvalBaseline.From(suite, report.Models, today);
            updated.Save(directory);
            yield return $"baseline for {suite.Suite} {(mode == "merge" && existing is not null ? "merged" : "written")}";
        }
    }

    /// <summary>Every model a result may depend on, so a saved run says what produced it.</summary>
    internal static IReadOnlyDictionary<string, string> ModelsInEffect()
    {
        var models = AiModels.InUse.ToDictionary(m => m.Key, m => m.Value);
        models["jev default"] = JevClient.DefaultModel;
        models["jev pronouns"] = ScopedPronounResolver.Model;
        models["jev take/drop"] = TakeDropSelector.Model;
        models["jev conversation gate"] = JevGatedParseConversation.Model;
        foreach (var variable in new[] { "OPENAI_MODEL", "OPENAI_BASE_URL", "JEV_MODEL" })
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value)
                models[variable] = value;
        return models;
    }
}
