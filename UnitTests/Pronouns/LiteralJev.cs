using System.Text.Json;
using System.Text.RegularExpressions;
using ZorkAI.Jev;
using Match = System.Text.RegularExpressions.Match;

namespace UnitTests.Pronouns;

/// <summary>
///     A stand-in for Jev that reads a take or drop command word for word: an object is asked for when the command
///     says one of its names, or when the question says a pronoun means it. It believes every fact it is told and
///     knows nothing else, so a test that passes with it shows the engine told Jev what it needed.
///     Pronoun questions are answered by <paramref name="pronouns" />.
/// </summary>
internal sealed class LiteralJev(FakeJev? pronouns = null) : IJevClient
{
    /// <summary>Every take/drop question asked, in order.</summary>
    public List<string> Questions { get; } = [];

    /// <summary>The state sent with each take/drop request, as JSON.</summary>
    public List<string> States { get; } = [];

    public Task<IReadOnlyDictionary<string, JevAnswer>?> AskAsync(string feature, object state,
        IReadOnlyDictionary<string, JevQuestion> questions, string? model = null,
        CancellationToken cancellationToken = default)
    {
        if (feature != "take-drop-selector")
            return pronouns!.AskAsync(feature, state, questions, model, cancellationToken);

        var json = JsonSerializer.Serialize(state);
        States.Add(json);
        Questions.AddRange(questions.Values.Select(q => q.Instructions));
        var command = JsonDocument.Parse(json).RootElement.GetProperty("command").GetString()!.ToLowerInvariant();
        var namesOffered = questions.Values.Select(q => Asked(q.Instructions)).SelectMany(NamesIn).ToList();
        return Task.FromResult<IReadOnlyDictionary<string, JevAnswer>?>(questions.ToDictionary(q => q.Key,
            q => new JevAnswer("noul", IsYes(q.Value.Instructions, command, namesOffered) ? 0.9 : 0.1, null, null, null, "{}")));
    }

    private static string Asked(string question) =>
        Regex.Match(question.Split('?', 2)[0], @"ask to \w+ the (.+)$").Groups[1].Value;

    private static IEnumerable<string> NamesIn(string description) =>
        Regex.Split(description, @" \(also called |, |\)")
            .Where(name => name.Length > 0 && !name.StartsWith("in the ") && !name.StartsWith("held by "));

    private static bool IsYes(string question, string command, IReadOnlyList<string> namesOffered)
    {
        if (question.Contains("exactly one object"))
            return !Regex.IsMatch(command, @"\b(and|all|everything|both|them)\b");

        var parts = question.Split('?', 2);
        if (parts[1].Contains("\" means this object"))
            return true;

        // A longer name that belongs to something else is not this object's: "kitchen card" is not "card".
        var names = NamesIn(Asked(question)).ToList();
        var othersNames = Regex.Matches(parts[1], "a \"([^\"]+)\"").Select((Match m) => m.Groups[1].Value)
            .Concat(namesOffered).Except(names);
        var wanted = othersNames.Aggregate(Regex.Split(command, @"\b(?:but|except)\b")[0], (text, other) =>
            names.Any(name => name.Contains(other)) ? text : Regex.Replace(text, $@"\b{Regex.Escape(other)}\b", ""));

        return names.Any(name => Regex.IsMatch(wanted, $@"\b{Regex.Escape(name)}\b"));
    }
}
