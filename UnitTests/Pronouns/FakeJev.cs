using ZorkAI.Jev;

namespace UnitTests.Pronouns;

/// <summary>
///     Answers each question with what <c>answer</c> says, by question key. One null answer makes the whole request
///     come back null, as the real client does for a failed call. Counts what it was asked.
/// </summary>
internal sealed class FakeJev(Func<string, JevQuestion, JevAnswer?> answer) : IJevClient
{
    public int Requests { get; private set; }

    public List<string> Models { get; } = [];

    /// <summary>The state sent with each request, as JSON.</summary>
    public List<string> States { get; } = [];

    public Task<IReadOnlyDictionary<string, JevAnswer>?> AskAsync(string feature, object state,
        IReadOnlyDictionary<string, JevQuestion> questions, string? model = null,
        CancellationToken cancellationToken = default)
    {
        Requests++;
        Models.Add(model ?? "");
        States.Add(System.Text.Json.JsonSerializer.Serialize(state));
        var answers = questions.ToDictionary(q => q.Key, q => answer(q.Key, q.Value));
        return Task.FromResult<IReadOnlyDictionary<string, JevAnswer>?>(answers.Values.Any(a => a is null)
            ? null
            : answers.ToDictionary(a => a.Key, a => a.Value!));
    }

    /// <summary>
    ///     The usual fake: the gate says how sure it is the word is a game thing; the choice picks the first option
    ///     whose key contains <paramref name="choice" /> (or the literal key), at
    ///     <paramref name="confidence" />.
    /// </summary>
    public static FakeJev Answering(string choice, double confidence, double gameThing) =>
        new((key, q) =>
        {
            var options = (IReadOnlyDictionary<string, string>)q.Criteria;
            if (options.ContainsKey("game_thing"))
                return new JevAnswer("choice", null, gameThing >= 0.5 ? "game_thing" : "not_a_thing",
                    Math.Max(gameThing, 1 - gameThing), new Dictionary<string, double> { ["game_thing"] = gameThing },
                    "{}");

            var picked = options.Keys.FirstOrDefault(k => k == choice) ?? options.Keys.First(k => k.Contains(choice));
            return new JevAnswer("choice", null, picked, confidence, null, "{}");
        });
}
