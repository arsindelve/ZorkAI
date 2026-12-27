using System.Reflection;
using ZorkAI.OpenAI;

namespace IntegrationTests.Evals;

/// <summary>
///     Keeps <c>Evals/catalog.json</c> true to the code. The catalog is how a run is planned and capped, so a
///     live fixture that is not in it would be a cost nobody was told about.
/// </summary>
[TestFixture]
public class EvalCatalogTests
{
    private static readonly string[] Providers = [AiCallMeter.OpenAI, AiCallMeter.Jev, AiCallMeter.Lambda];

    /// <summary>Every concrete fixture that only runs when asked for: explicit itself, or by inheritance.</summary>
    private static IEnumerable<Type> ExplicitFixtures() =>
        typeof(EvalCatalogTests).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetCustomAttributes<ExplicitAttribute>(true).Any())
            .Where(t => t.GetMethods().Any(m => m.GetCustomAttributes(true).Any(a => a is TestAttribute or TestCaseAttribute or TestCaseSourceAttribute)));

    [Test]
    public void Should_ListEveryExplicitFixture()
    {
        var missing = ExplicitFixtures().Select(t => t.Name).Except(EvalCatalog.Suites.Keys).Order();

        missing.Should().BeEmpty("every live fixture must say in Evals/catalog.json what it is for and what it calls");
    }

    [Test]
    public void Should_ListNothingThatIsNotAnExplicitFixture()
    {
        var stale = EvalCatalog.Suites.Keys.Except(ExplicitFixtures().Select(t => t.Name)).Order();

        stale.Should().BeEmpty("a catalog entry for a fixture that is gone, or no longer explicit, plans a run wrongly");
    }

    [Test]
    public void Should_NameOnlyProvidersTheBudgetCaps()
    {
        foreach (var (name, suite) in EvalCatalog.Suites)
        {
            suite.Calls.Keys.Should().BeSubsetOf(Providers, $"{name} must name providers the budget knows");
            suite.Calls.Values.Should().OnlyContain(calls => calls > 0, $"{name}: leave a provider out rather than list it at zero");
            suite.What.Should().NotBeNullOrWhiteSpace();
        }
    }

    [Test]
    public void Should_NeverRunALiveFixtureInTheNormalTestRun()
    {
        // The normal run is CI. A fixture that calls a model must be explicit, and so must be in the catalog;
        // this is the other half: nothing that builds a real client may sit in a fixture that is not explicit.
        var liveClients = new[] { "ChatGPTClient", "OpenAIParser", "OpenAITakeAndDropListParser", "PronounResolver" };
        var sources = Directory.GetFiles(Path.Combine(EvalPaths.RepositoryRoot!, "IntegrationTests"), "*.cs",
                SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") &&
                        !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

        foreach (var file in sources)
        {
            var text = File.ReadAllText(file);
            if (!liveClients.Any(c => text.Contains($"new {c}(")))
                continue;

            var fixtures = System.Text.RegularExpressions.Regex.Matches(text, @"(?:public|internal) (?:static |sealed |abstract )*class (\w+)")
                .Select(m => m.Groups[1].Value).ToList();
            fixtures.Should().Contain(f => EvalCatalog.Suites.ContainsKey(f) || f == "LiveGame",
                $"{Path.GetFileName(file)} builds a live model client, so its fixture must be explicit and catalogued");
        }
    }
}
