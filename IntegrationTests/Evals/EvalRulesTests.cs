using ZorkAI.OpenAI;

namespace IntegrationTests.Evals;

/// <summary>
///     The rules the live runs are held to: the spending cap, what counts as a new failure, and when a baseline
///     may be replaced. No network and no model, so these run in CI on every build.
/// </summary>
[TestFixture]
public class EvalRulesTests
{
    private static readonly AiCall OpenAI = new(AiCallMeter.OpenAI, "m");
    private static readonly AiCall Jev = new(AiCallMeter.Jev, "j");

    private static readonly IReadOnlyDictionary<string, EvalSuite> Catalog = new Dictionary<string, EvalSuite>
    {
        ["Parser"] = new(EvalTier.Eval, "parser", new Dictionary<string, double> { [AiCallMeter.OpenAI] = 1 }),
        ["Lenient"] = new(EvalTier.Eval, "lenient", new Dictionary<string, double> { [AiCallMeter.Jev] = 1 }, Tolerance: 1)
    };

    private static EvalBudget Budget(int openAi = 10, int jev = 10, string? test = "t1") =>
        new(new Dictionary<string, int> { [AiCallMeter.OpenAI] = openAi, [AiCallMeter.Jev] = jev }, () => test);

    private static EvalSession Session(EvalBudget budget, params EvalBaseline[] baselines) =>
        new(budget, Catalog, suite => baselines.FirstOrDefault(b => b.Suite == suite));

    private static EvalBaseline Baseline(string suite, int runs, int cases, params (string Case, int Failed)[] failures) =>
        new(suite, runs, cases, failures.ToDictionary(f => f.Case, f => f.Failed), null, null, null);

    private static readonly IReadOnlyDictionary<string, string> NoModels = new Dictionary<string, string>();

    [TestFixture]
    public class TheBudget
    {
        [Test]
        public void Should_RefuseTheCall_When_TheCapIsReached()
        {
            var budget = Budget(openAi: 2);
            budget.BeforeCall(OpenAI);
            budget.BeforeCall(OpenAI);

            var third = () => budget.BeforeCall(OpenAI);

            third.Should().Throw<AiCallRefusedException>().WithMessage("*EVAL_MAX_OPENAI_CALLS*");
            budget.Usage()[AiCallMeter.OpenAI].Should().Be(new ProviderUsage(2, 2, 1, 0, 0));
        }

        [Test]
        public void Should_RefuseEveryCall_When_TheCapIsZero()
        {
            var budget = Budget(openAi: 0);

            var first = () => budget.BeforeCall(OpenAI);

            first.Should().Throw<AiCallRefusedException>();
        }

        [Test]
        public void Should_CapEachProviderOnItsOwn()
        {
            var budget = Budget(openAi: 1, jev: 5);
            budget.BeforeCall(OpenAI);

            var jev = () => budget.BeforeCall(Jev);

            jev.Should().NotThrow("spending the OpenAI budget must not stop Jev");
        }

        [Test]
        public void Should_CountButNeverRefuse_When_TheServerIsSelfHosted()
        {
            var budget = Budget(openAi: 0);
            var local = new AiCall(AiCallMeter.SelfHosted, "llama");

            for (var i = 0; i < 100; i++) budget.BeforeCall(local);

            budget.Usage()[AiCallMeter.SelfHosted].Should().Be(new ProviderUsage(-1, 100, 0, 0, 0));
        }

        [Test]
        public void Should_HoldTheCap_When_CallsArriveTogether()
        {
            var budget = Budget(openAi: 50);
            var refused = 0;

            Parallel.For(0, 500, _ =>
            {
                try { budget.BeforeCall(OpenAI); }
                catch (AiCallRefusedException) { Interlocked.Increment(ref refused); }
            });

            budget.Usage()[AiCallMeter.OpenAI].Calls.Should().Be(50);
            refused.Should().Be(450);
        }

        [Test]
        public void Should_SayWhatATestSpent_AndThatItWasCutShort()
        {
            var budget = Budget(openAi: 1);
            budget.BeforeCall(OpenAI);
            budget.AfterCall(OpenAI, 120, 8);
            budget.BeforeCall(Jev);
            try { budget.BeforeCall(OpenAI); } catch (AiCallRefusedException) { }

            var usage = budget.Take("t1");

            usage.Calls.Should().BeEquivalentTo(new Dictionary<string, int> { [AiCallMeter.OpenAI] = 1, [AiCallMeter.Jev] = 1 });
            (usage.InputTokens, usage.OutputTokens).Should().Be((120, 8));
            usage.RefusedProviders.Should().Equal(AiCallMeter.OpenAI);
            budget.Take("t1").Calls.Should().BeEmpty("a test's spending is handed over once");
        }

        [TestCase(null, EvalBudget.DefaultOpenAICalls)]
        [TestCase("", EvalBudget.DefaultOpenAICalls)]
        [TestCase("0", 0)]
        [TestCase(" 150 ", 150)]
        public void Should_ReadTheCapFromTheEnvironment(string? value, int expected)
        {
            var budget = EvalBudget.FromEnvironment(name => name == "EVAL_MAX_OPENAI_CALLS" ? value : null, () => null);

            budget.Usage()[AiCallMeter.OpenAI].Cap.Should().Be(expected);
        }

        [TestCase("unlimited")]
        [TestCase("-1")]
        [TestCase("1e9")]
        [TestCase("12.5")]
        public void Should_StopTheRun_When_TheCapIsNotAWholeNumber(string value)
        {
            // A typo must never read as "no limit".
            var reading = () => EvalBudget.FromEnvironment(name => name == "EVAL_MAX_OPENAI_CALLS" ? value : null, () => null);

            reading.Should().Throw<InvalidOperationException>().WithMessage("*EVAL_MAX_OPENAI_CALLS*");
        }

        [Test]
        public void Should_KeepTheDefaultsSmall()
        {
            // The default is what an accidental "run everything" gets. Raising it is a spending decision.
            EvalBudget.DefaultOpenAICalls.Should().BeLessThanOrEqualTo(25);
            EvalBudget.DefaultLambdaCalls.Should().BeLessThanOrEqualTo(25);
        }
    }

    [TestFixture]
    public class TheSession
    {
        [Test]
        public void Should_WarnOnly_When_TheFailureIsInTheBaseline()
        {
            var session = Session(Budget(), Baseline("Parser", 2, 10, ("known", 1)));

            session.Finish("t1", "Parser", "known", passed: false, skipped: false, 5, "wrong")
                .Should().Be(CaseAction.WarnKnownFailure);
            session.Finish("t1", "Parser", "fresh", passed: false, skipped: false, 5, "wrong")
                .Should().Be(CaseAction.Keep);
        }

        [Test]
        public void Should_ReportTheCaseAsNotRun_When_TheBudgetCutItShort()
        {
            var budget = Budget(openAi: 0);
            var session = Session(budget);
            try { budget.BeforeCall(OpenAI); } catch (AiCallRefusedException) { }

            // It "passed" only because its call was refused and nothing was checked.
            var action = session.Finish("t1", "Parser", "case", passed: true, skipped: false, 5, null);

            action.Should().Be(CaseAction.SkipOverBudget);
            var suite = session.Report(NoModels).Suites.Single();
            (suite.Ran, suite.OverBudget, suite.Verdict).Should().Be((0, 1, "incomplete"));
        }

        [Test]
        public void Should_SkipLaterCases_When_AProviderTheFixtureUsesIsSpent()
        {
            var budget = Budget(openAi: 0);
            var session = Session(budget);
            session.ReasonToSkip("Parser").Should().BeNull("nothing has been refused yet");
            try { budget.BeforeCall(OpenAI); } catch (AiCallRefusedException) { }

            session.ReasonToSkip("Parser").Should().Contain("EVAL_MAX_OPENAI_CALLS");
            session.ReasonToSkip("Lenient").Should().BeNull("it only calls Jev");
            session.ReasonToSkip("NotInTheCatalog").Should().BeNull();
        }

        [Test]
        public void Should_SayRegressed_When_ACaseFailsThatTheBaselineDoesNotList()
        {
            var session = Session(Budget(), Baseline("Parser", 1, 3, ("known", 1), ("mended", 1)));
            session.Finish("a", "Parser", "known", false, false, 1, "x");
            session.Finish("b", "Parser", "mended", true, false, 1, null);
            session.Finish("c", "Parser", "fresh", false, false, 1, "x");

            var suite = session.Report(NoModels).Suites.Single();

            suite.Verdict.Should().Be("regressed");
            suite.NewFailures.Should().Equal("fresh");
            suite.KnownFailures.Should().Equal("known");
            suite.Fixed.Should().Equal("mended");
            (suite.Passed, suite.Ran).Should().Be((1, 3));
        }

        [Test]
        public void Should_SayOk_When_OnlyKnownFailuresFail()
        {
            var session = Session(Budget(), Baseline("Parser", 1, 2, ("known", 1)));
            session.Finish("a", "Parser", "known", false, false, 1, "x");
            session.Finish("b", "Parser", "fine", true, false, 1, null);

            var report = session.Report(NoModels);

            report.Suites.Single().Verdict.Should().Be("ok");
            report.Verdict.Should().Be("ok");
        }

        [Test]
        public void Should_AllowNewFailuresUpToTheFixturesTolerance()
        {
            var one = Session(Budget(), Baseline("Lenient", 1, 2));
            one.Finish("a", "Lenient", "first", false, false, 1, "x");
            one.Report(NoModels).Suites.Single().Verdict.Should().Be("ok");

            var two = Session(Budget(), Baseline("Lenient", 1, 2));
            two.Finish("a", "Lenient", "first", false, false, 1, "x");
            two.Finish("b", "Lenient", "second", false, false, 1, "x");
            two.Report(NoModels).Suites.Single().Verdict.Should().Be("regressed");
        }

        [Test]
        public void Should_SayNoBaseline_When_ThereIsNothingToCompareWith()
        {
            var session = Session(Budget());
            session.Finish("a", "Parser", "fine", true, false, 1, null);

            session.Report(NoModels).Suites.Single().Verdict.Should().Be("no baseline");
        }

        [Test]
        public void Should_AverageAScoreAcrossTheCasesThatGaveOne()
        {
            var session = Session(Budget());
            session.Score("a", "judge", 0.9);
            session.Finish("a", "Parser", "one", true, false, 1, null);
            session.Score("b", "judge", 0.5);
            session.Finish("b", "Parser", "two", true, false, 1, null);
            session.Finish("c", "Parser", "three", true, false, 1, null);

            session.Report(NoModels).Suites.Single().Scores.Should().Equal(new Dictionary<string, double> { ["judge"] = 0.7 });
        }

        [Test]
        public void Should_HaveNothingToSave_When_NoCaseMadeACall()
        {
            var session = Session(Budget());
            session.Finish("a", "Parser", "offline", true, false, 1, null);

            session.RanLiveCases.Should().BeFalse("the CI run makes no calls and must leave no results file");
        }
    }

    [TestFixture]
    public class TheBaseline
    {
        private string _directory = null!;

        [SetUp]
        public void SetUp() => _directory = Directory.CreateTempSubdirectory("eval-baselines").FullName;

        [TearDown]
        public void TearDown() => Directory.Delete(_directory, true);

        private static RunReport Run(string suite, int passed, string[] failed, int overBudget = 0)
        {
            var budget = Budget(openAi: overBudget > 0 ? 0 : 1000);
            var session = Session(budget);
            for (var i = 0; i < passed; i++) session.Finish($"p{i}", suite, $"pass-{i}", true, false, 1, null);
            foreach (var name in failed) session.Finish(name, suite, name, false, false, 1, "x");
            for (var i = 0; i < overBudget; i++)
            {
                try { budget.BeforeCall(OpenAI); } catch (AiCallRefusedException) { }
                session.Finish("t1", suite, $"cut-{i}", false, false, 1, "x");
            }

            return session.Report(NoModels);
        }

        private string[] Update(RunReport report, string mode) =>
            IntegrationTestSetup.UpdateBaselines(report, mode, _directory, "2026-12-27").ToArray();

        [Test]
        public void Should_WriteTheRunAsTheBaseline()
        {
            Update(Run("Parser", 8, ["b", "a"]), "write");

            var saved = EvalBaseline.Load(_directory, "Parser")!;
            (saved.Runs, saved.Cases).Should().Be((1, 10));
            saved.Failures.Should().Equal(new Dictionary<string, int> { ["a"] = 1, ["b"] = 1 });
            saved.PassRate.Should().BeApproximately(0.8, 1e-9);
            saved.Updated.Should().Be("2026-12-27");
        }

        [Test]
        public void Should_AddTheRunToTheBaseline_When_Merging()
        {
            Update(Run("Parser", 9, ["flaky"]), "write");
            Update(Run("Parser", 10, []), "merge");
            Update(Run("Parser", 8, ["flaky", "other"]), "merge");

            var saved = EvalBaseline.Load(_directory, "Parser")!;
            (saved.Runs, saved.Cases).Should().Be((3, 10));
            saved.Failures.Should().Equal(new Dictionary<string, int> { ["flaky"] = 2, ["other"] = 1 });
            saved.PassRate.Should().BeApproximately(0.9, 1e-9);
        }

        [Test]
        public void Should_LeaveTheBaselineAlone_When_TheBudgetCutTheRunShort()
        {
            Update(Run("Parser", 10, []), "write");

            var lines = Update(Run("Parser", 10, [], overBudget: 1), "write");

            lines.Should().ContainSingle().Which.Should().Contain("incomplete");
            EvalBaseline.Load(_directory, "Parser")!.Cases.Should().Be(10);
        }

        [Test]
        public void Should_LeaveTheBaselineAlone_When_FewerCasesRanThanItHas()
        {
            Update(Run("Parser", 10, []), "write");

            // One test run from the IDE with EVAL_BASELINE still set must not become "the suite".
            var lines = Update(Run("Parser", 1, []), "write");

            lines.Should().ContainSingle().Which.Should().Contain("1 cases ran, it has 10");
            EvalBaseline.Load(_directory, "Parser")!.Cases.Should().Be(10);
        }

        [Test]
        public void Should_WriteNothing_When_NoModeIsSet()
        {
            Update(Run("Parser", 10, []), "").Should().BeEmpty();
            Directory.GetFiles(_directory).Should().BeEmpty();
        }

        [Test]
        public void Should_StopTheRun_When_TheModeIsNotOneItKnows()
        {
            var updating = () => Update(Run("Parser", 10, []), "yes");

            updating.Should().Throw<InvalidOperationException>().WithMessage("*EVAL_BASELINE*");
        }
    }
}
