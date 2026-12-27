using ZorkAI.OpenAI;

namespace IntegrationTests.Evals;

/// <summary>What one provider has been asked for in this run.</summary>
public sealed record ProviderUsage(int Cap, int Calls, int Refused, long InputTokens, long OutputTokens);

/// <summary>What one test spent, and whether the budget stopped any of its calls.</summary>
public sealed record TestUsage(IReadOnlyDictionary<string, int> Calls, long InputTokens, long OutputTokens,
    IReadOnlyList<string> RefusedProviders);

/// <summary>
///     The spending cap for a test run: a fixed number of calls to each paid provider, after which every further
///     call is refused before it is sent. Installed as the process's <see cref="AiCallMeter" />, so it counts
///     the calls the engine makes with clients of its own as well as the ones a test makes directly.
///     <para>
///     The caps come from <c>EVAL_MAX_OPENAI_CALLS</c>, <c>EVAL_MAX_JEV_CALLS</c> and
///     <c>EVAL_MAX_LAMBDA_CALLS</c>. The defaults are small on purpose: enough for a few tests run from the IDE,
///     far too few to run the project by accident. A self-hosted OpenAI-compatible server costs nothing, so it
///     is counted but never capped.
///     </para>
/// </summary>
/// <param name="caps">The most calls allowed, by provider. A provider that is not listed is not capped.</param>
/// <param name="currentTest">The id of the test running on this thread, or null for none.</param>
public sealed class EvalBudget(IReadOnlyDictionary<string, int> caps, Func<string?> currentTest) : IAiCallMeter
{
    public const int DefaultOpenAICalls = 25;
    public const int DefaultJevCalls = 300;
    public const int DefaultLambdaCalls = 25;

    /// <summary>The variable that sets each provider's cap, and the cap without it.</summary>
    public static readonly IReadOnlyDictionary<string, (string Variable, int Default)> Settings =
        new Dictionary<string, (string, int)>
        {
            [AiCallMeter.OpenAI] = ("EVAL_MAX_OPENAI_CALLS", DefaultOpenAICalls),
            [AiCallMeter.Jev] = ("EVAL_MAX_JEV_CALLS", DefaultJevCalls),
            [AiCallMeter.Lambda] = ("EVAL_MAX_LAMBDA_CALLS", DefaultLambdaCalls)
        };

    private readonly object _lock = new();
    private readonly Dictionary<string, Counter> _providers = new();
    private readonly Dictionary<string, TestCounter> _tests = new();

    private sealed class Counter
    {
        public int Calls, Refused;
        public long Input, Output;
    }

    private sealed class TestCounter
    {
        public readonly Dictionary<string, int> Calls = new();
        public readonly List<string> Refused = [];
        public long Input, Output;
    }

    /// <summary>
    ///     Reads the caps. A value that is not a whole number of zero or more is an error, never "no cap": a typo
    ///     must not turn the limit off.
    /// </summary>
    public static EvalBudget FromEnvironment(Func<string, string?> getVariable, Func<string?> currentTest)
    {
        var caps = new Dictionary<string, int>();
        foreach (var (provider, (variable, fallback)) in Settings)
        {
            var text = getVariable(variable)?.Trim();
            if (string.IsNullOrEmpty(text))
                caps[provider] = fallback;
            else if (int.TryParse(text, out var cap) && cap >= 0)
                caps[provider] = cap;
            else
                throw new InvalidOperationException(
                    $"{variable} is '{text}'. It must be a whole number of calls, zero or more.");
        }

        return new EvalBudget(caps, currentTest);
    }

    public void BeforeCall(AiCall call)
    {
        var test = currentTest();
        lock (_lock)
        {
            var counter = Provider(call.Provider);
            if (caps.TryGetValue(call.Provider, out var cap) && counter.Calls >= cap)
            {
                counter.Refused++;
                if (test is not null)
                    Test(test).Refused.Add(call.Provider);
                throw new AiCallRefusedException(RefusalMessage(call.Provider, cap));
            }

            counter.Calls++;
            if (test is not null)
            {
                var calls = Test(test).Calls;
                calls[call.Provider] = calls.GetValueOrDefault(call.Provider) + 1;
            }
        }
    }

    public void AfterCall(AiCall call, int inputTokens, int outputTokens)
    {
        var test = currentTest();
        lock (_lock)
        {
            var counter = Provider(call.Provider);
            counter.Input += inputTokens;
            counter.Output += outputTokens;
            if (test is null) return;
            Test(test).Input += inputTokens;
            Test(test).Output += outputTokens;
        }
    }

    /// <summary>The provider that has refused a call, if any of <paramref name="providers" /> has.</summary>
    public string? SpentAmong(IEnumerable<string> providers)
    {
        lock (_lock)
            return providers.FirstOrDefault(p => _providers.TryGetValue(p, out var counter) && counter.Refused > 0);
    }

    /// <summary>What the test spent; forgets it, so a test's id can be reused.</summary>
    public TestUsage Take(string test)
    {
        lock (_lock)
        {
            if (!_tests.Remove(test, out var counter))
                return new TestUsage(new Dictionary<string, int>(), 0, 0, []);
            return new TestUsage(counter.Calls, counter.Input, counter.Output, counter.Refused.Distinct().ToList());
        }
    }

    /// <summary>Every provider that was called or capped, with its cap (-1 for none).</summary>
    public IReadOnlyDictionary<string, ProviderUsage> Usage()
    {
        lock (_lock)
            return caps.Keys.Union(_providers.Keys).Order().ToDictionary(p => p, p =>
            {
                var counter = _providers.GetValueOrDefault(p) ?? new Counter();
                return new ProviderUsage(caps.GetValueOrDefault(p, -1), counter.Calls, counter.Refused,
                    counter.Input, counter.Output);
            });
    }

    public static string RefusalMessage(string provider, int cap) =>
        Settings.TryGetValue(provider, out var setting)
            ? $"The budget of {cap} {provider} calls for this run is spent. Raise {setting.Variable} to allow more."
            : $"The budget of {cap} {provider} calls for this run is spent.";

    private Counter Provider(string provider) =>
        _providers.TryGetValue(provider, out var counter) ? counter : _providers[provider] = new Counter();

    private TestCounter Test(string test) =>
        _tests.TryGetValue(test, out var counter) ? counter : _tests[test] = new TestCounter();
}
