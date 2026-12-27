using IntegrationTests.Evals;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

// Every test in the assembly, so no live fixture can be added without its calls being counted and capped.
[assembly: EvalRecorder]

namespace IntegrationTests.Evals;

/// <summary>
///     Tells the run's <see cref="EvalSession" /> about every test: skips one whose provider's budget is already
///     spent, and afterwards records what it cost and how it ended. A failure the fixture's baseline already
///     lists is reported as a warning, and a test the budget cut short as not run, so the only red tests are
///     new failures.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class EvalRecorderAttribute : Attribute, ITestAction
{
    public ActionTargets Targets => ActionTargets.Test;

    public void BeforeTest(ITest test)
    {
        if (Eval.Session?.ReasonToSkip(SuiteOf(test)) is { } reason)
            Assert.Ignore(reason);
    }

    public void AfterTest(ITest test)
    {
        if (Eval.Session is not { } session)
            return;

        var result = TestExecutionContext.CurrentContext.CurrentResult;
        var status = result.ResultState.Status;
        var action = session.Finish(test.Id, SuiteOf(test), CaseOf(test),
            passed: status == TestStatus.Passed,
            skipped: status is TestStatus.Skipped or TestStatus.Inconclusive or TestStatus.Warning,
            result.Duration * 1000, result.Message);

        switch (action)
        {
            case CaseAction.WarnKnownFailure:
                result.SetResult(ResultState.Warning, "Known failure (listed in the baseline). " + result.Message);
                break;
            case CaseAction.SkipOverBudget:
                result.SetResult(ResultState.Ignored,
                    "Not run to the end: the call budget for this run was spent. See EVAL_MAX_OPENAI_CALLS, " +
                    "EVAL_MAX_JEV_CALLS and EVAL_MAX_LAMBDA_CALLS.");
                break;
        }
    }

    /// <summary>The fixture's class name: for an inherited test, the fixture it runs in, not where it is written.</summary>
    internal static string SuiteOf(ITest test) =>
        test.TypeInfo?.Type.Name ?? test.ClassName?.Split('.').Last() ?? "(none)";

    /// <summary>The case's name, with its method in front when the name alone does not say (several methods can share a source).</summary>
    internal static string CaseOf(ITest test) =>
        test.MethodName is { } method && !test.Name.StartsWith(method, StringComparison.Ordinal)
            ? $"{method}: {test.Name}"
            : test.Name;
}

/// <summary>What a live test may say to the run it is part of.</summary>
public static class Eval
{
    /// <summary>The run in progress; set by <c>IntegrationTestSetup</c>.</summary>
    internal static EvalSession? Session { get; set; }

    /// <summary>
    ///     Records a number about the running case that is worth watching but not yet trusted to fail it, such as
    ///     a judge's probability. The run's summary shows each score's mean beside the baseline's.
    /// </summary>
    public static void Score(string name, double value)
    {
        if (TestExecutionContext.CurrentContext.CurrentTest is { IsSuite: false } test)
            Session?.Score(test.Id, name, value);
    }
}
