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
        if (feature == "which-one-reply")
            return Task.FromResult<IReadOnlyDictionary<string, JevAnswer>?>(ReadReply(state, questions));

        if (feature != "take-drop-selector")
            return pronouns!.AskAsync(feature, state, questions, model, cancellationToken);

        var json = JsonSerializer.Serialize(state);
        States.Add(json);
        Questions.AddRange(questions.Values.Select(q => q.Instructions));
        var command = JsonDocument.Parse(json).RootElement.GetProperty("command").GetString()!.ToLowerInvariant();
        var namesOffered = questions.Values.Select(q => Asked(q.Instructions)).SelectMany(NamesIn).ToList();
        return Task.FromResult<IReadOnlyDictionary<string, JevAnswer>?>(questions.ToDictionary(q => q.Key,
            q => YesOrNo(IsYes(q.Value.Instructions, command, namesOffered))));
    }

    private static JevAnswer YesOrNo(bool yes) => new("noul", yes ? 0.9 : 0.1, null, null, null, "{}");

    /// <summary>A reply is another command when it starts with a verb the question was not about.</summary>
    private Dictionary<string, JevAnswer> ReadReply(object state, IReadOnlyDictionary<string, JevQuestion> questions)
    {
        var json = JsonSerializer.Serialize(state, new JsonSerializerOptions
            { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        States.Add(json);
        var root = JsonDocument.Parse(json).RootElement;
        var reply = root.GetProperty("reply").GetString()!.ToLowerInvariant();
        var verb = root.GetProperty("player_was_asking_to").GetString()!.Split(' ')[0];
        var anotherCommand = Regex.IsMatch(reply, @"^(take|drop|examine|go)\b") && !reply.StartsWith(verb);

        return questions.ToDictionary(q => q.Key, q =>
        {
            if (q.Value.Type == "noul")
                return YesOrNo(anotherCommand);

            var options = (IReadOnlyDictionary<string, string>)q.Value.Criteria;
            // A word only one of them has, such as "brass", picks that one.
            var named = options.Where(one => one.Key != "does_not_say" && one.Key.Split(' ')
                .Except(options.Where(other => other.Key != one.Key).SelectMany(other => other.Key.Split(' ')))
                .Any(word => Regex.IsMatch(reply, $@"\b{Regex.Escape(word)}\b"))).Select(o => o.Key).ToList();
            return new JevAnswer("choice", null, named.Count == 1 ? named[0] : "does_not_say", 0.95, null, "{}");
        });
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

        if (question.Contains("none of the listed objects"))
            return Regex.Split(Regex.Split(command, @"\b(?:but|except)\b")[0], @"\band\b|,|^\w+")
                .Select(part => Regex.Replace(part, @"\b(the|a|an)\b", "").Trim())
                .Any(part => part.Length > 0 && !Regex.IsMatch(part, @"\b(all|everything|both|them|it)\b") &&
                             !namesOffered.Any(name => Regex.IsMatch(part, $@"\b{Regex.Escape(name)}\b")));

        var parts = question.Split('?', 2);
        if (parts[1].Contains("\" means this object"))
            return true;

        // A longer name that belongs to something else is not this object's: "kitchen card" is not "card".
        var names = NamesIn(Asked(question)).ToList();
        var othersNames = Regex.Matches(parts[1], "a \"([^\"]+)\"").Select((Match m) => m.Groups[1].Value)
            .Concat(namesOffered).Except(names);
        var wanted = othersNames.OrderByDescending(name => name.Length).Aggregate(Regex.Split(command, @"\b(?:but|except)\b")[0], (text, other) =>
            names.Any(name => name.Contains(other)) ? text : Regex.Replace(text, $@"\b{Regex.Escape(other)}\b", ""));

        return names.Any(name => Regex.IsMatch(wanted, $@"\b{Regex.Escape(name)}\b"));
    }
}
