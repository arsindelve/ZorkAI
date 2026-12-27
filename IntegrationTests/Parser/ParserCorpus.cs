using System.Text.Json;
using System.Text.RegularExpressions;

namespace IntegrationTests.Parser;

/// <summary>
///     One command a real player typed, the room it was typed in, and the parse it should get.
///     See <c>Parser/README.md</c>.
/// </summary>
/// <param name="Id">The case's name in the results: never reuse one.</param>
/// <param name="Input">What the player typed, as they typed it.</param>
/// <param name="Room">The Zork I location class the parser is told the player is in.</param>
/// <param name="Intent">The <c>&lt;intent&gt;</c> the parser should give.</param>
/// <param name="Direction">For a move, the <c>&lt;direction&gt;</c>.</param>
/// <param name="Verbs">For an act, every <c>&lt;verb&gt;</c> that would be right.</param>
/// <param name="Nouns">One entry per noun the parse should have, each a list of the names that are right for it.</param>
/// <param name="Prepositions">For two nouns, every <c>&lt;preposition&gt;</c> that would be right.</param>
/// <param name="Category">What makes the command hard, for the breakdown.</param>
public sealed record ParserCase(string Id, string Input, string Room, string Intent, string? Direction,
    IReadOnlyList<string>? Verbs, IReadOnlyList<IReadOnlyList<string>>? Nouns, IReadOnlyList<string>? Prepositions,
    string Category)
{
    public override string ToString() => Id;
}

public static partial class ParserCorpus
{
    public const string FileName = "real-zork1-commands.json";

    public static readonly string[] Intents = ["move", "goto", "board", "disembark", "take", "drop", "look", "inventory", "act"];

    public static readonly string[] Directions =
    [
        "in", "out", "enter", "exit", "up", "down", "east", "west", "north", "south", "north-west", "north-east",
        "south-west", "south-east"
    ];

    private static readonly Lazy<IReadOnlyList<ParserCase>> Loaded = new(() =>
        JsonSerializer.Deserialize<List<ParserCase>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Parser", FileName)), Evals.EvalCatalog.Json)!);

    public static IReadOnlyList<ParserCase> Cases => Loaded.Value;

    /// <summary>The location class a case names, or null when there is none.</summary>
    public static Type? RoomType(ParserCase parserCase) =>
        typeof(ZorkOne.Location.WestOfHouse).Assembly.GetTypes().FirstOrDefault(t =>
            t.Name == parserCase.Room && typeof(Model.Location.ILocation).IsAssignableFrom(t) && !t.IsAbstract);

    /// <summary>
    ///     Everything wrong with the parser's answer to a case, or nothing. The answer is the tags the model
    ///     wrote: the intent must be the one expected, and so must the direction; the verb and each noun must
    ///     be one of the accepted ones, with no noun missing and none extra.
    /// </summary>
    public static IReadOnlyList<string> Problems(ParserCase expected, string? answer)
    {
        if (string.IsNullOrWhiteSpace(answer))
            return ["the parser gave no answer"];

        var problems = new List<string>();
        var intent = Tags(answer, "intent").FirstOrDefault();
        if (intent != expected.Intent)
            problems.Add($"intent is '{intent}', expected '{expected.Intent}'");

        if (expected.Direction is not null && Tags(answer, "direction").FirstOrDefault() != expected.Direction)
            problems.Add($"direction is '{Tags(answer, "direction").FirstOrDefault()}', expected '{expected.Direction}'");

        if (expected.Verbs is not null && !expected.Verbs.Contains(Tags(answer, "verb").FirstOrDefault() ?? ""))
            problems.Add($"verb is '{Tags(answer, "verb").FirstOrDefault()}', expected one of: {string.Join(", ", expected.Verbs)}");

        if (expected.Nouns is not null)
        {
            var nouns = Tags(answer, "noun").Select(Bare).ToList();
            var unmatched = nouns.ToList();
            foreach (var accepted in expected.Nouns)
            {
                var found = unmatched.FirstOrDefault(accepted.Contains);
                if (found is null)
                    problems.Add($"no noun is any of: {string.Join(", ", accepted)} (nouns: {string.Join(", ", nouns)})");
                else
                    unmatched.Remove(found);
            }

            if (unmatched.Count > 0)
                problems.Add($"unexpected noun: {string.Join(", ", unmatched)}");
        }

        if (expected.Prepositions is not null &&
            !expected.Prepositions.Contains(Tags(answer, "preposition").FirstOrDefault() ?? ""))
            problems.Add($"preposition is '{Tags(answer, "preposition").FirstOrDefault()}', expected one of: {string.Join(", ", expected.Prepositions)}");

        return problems;
    }

    private static List<string> Tags(string answer, string tag)
    {
        return Regex.Matches(answer, $"<{tag}>(.*?)</{tag}>", RegexOptions.IgnoreCase | RegexOptions.Singleline)
            .Select(m => Spaces().Replace(m.Groups[1].Value, " ").Trim().ToLowerInvariant()).ToList();
    }

    // "the small mailbox" and "small mailbox" are the same answer.
    private static string Bare(string noun) => Article().Replace(noun, "");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^(the|a|an|my|some) ")]
    private static partial Regex Article();
}
