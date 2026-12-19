using System.Text.RegularExpressions;

namespace GameEngine.Pronouns;

/// <summary>A pronoun found in a command.</summary>
/// <param name="Index">The word's position in the command, counting every word from 0.</param>
/// <param name="Word">The pronoun, lower case, without a contraction (<c>that's</c> is <c>that</c>).</param>
/// <param name="Start">Where the word starts in the command.</param>
/// <param name="End">Where the whole token ends, contraction included.</param>
public sealed record FoundPronoun(int Index, string Word, int Start, int End);

/// <summary>
///     Finds the words the pronoun resolver has to decide about, and the bits of the command around them. The
///     pronoun corpus (<c>IntegrationTests/Pronouns</c>) was built with the same rules, and its integrity tests hold
///     the two together.
/// </summary>
public static partial class PronounSlots
{
    public static readonly IReadOnlySet<string> Pronouns =
        new HashSet<string> { "it", "them", "him", "her", "this", "that", "these", "those" };

    public static readonly IReadOnlySet<string> Plural = new HashSet<string> { "them", "these", "those" };
    public static readonly IReadOnlySet<string> Personal = new HashSet<string> { "him", "her" };
    public static readonly IReadOnlySet<string> Demonstratives = new HashSet<string> { "this", "that", "these", "those" };

    [GeneratedRegex("[A-Za-z]+(?:'[A-Za-z]+)?")]
    private static partial Regex Word();

    [GeneratedRegex(@"\band\b|\bthen\b|[,.;]")]
    private static partial Regex ClauseBreak();

    /// <summary>Every pronoun in the command, with contractions cut back to the pronoun (<c>it's</c> is <c>it</c>).</summary>
    public static IReadOnlyList<FoundPronoun> Find(string command) =>
        Word().Matches(command)
            .Select((m, i) => (m, i, word: m.Value.ToLowerInvariant().Split('\'')[0]))
            .Where(x => Pronouns.Contains(x.word))
            .Select(x => new FoundPronoun(x.i, x.word, x.m.Index, x.m.Index + x.m.Length))
            .ToList();

    /// <summary>The command with the word in brackets: <c>open [it] with the key</c>.</summary>
    public static string Marked(string command, FoundPronoun pronoun) =>
        $"{command[..pronoun.Start]}[{command[pronoun.Start..pronoun.End]}]{command[pronoun.End..]}";

    /// <summary>
    ///     The rest of the word's own clause, lower case and without the word: clauses end at "and", "then", a comma,
    ///     a full stop or a semicolon.
    /// </summary>
    public static string ClauseOf(string command, FoundPronoun pronoun)
    {
        var lower = command.ToLowerInvariant();
        var bounds = new List<int> { 0 };
        bounds.AddRange(ClauseBreak().Matches(lower).Select(m => m.Index + m.Length));
        bounds.Add(command.Length);
        for (var i = 0; i + 1 < bounds.Count; i++)
            if (bounds[i] <= pronoun.Start && pronoun.Start < bounds[i + 1])
                return $"{lower[bounds[i]..pronoun.Start]} {lower[pronoun.End..bounds[i + 1]]}";
        return "";
    }

    /// <summary>The words after the pronoun, lower case: "that" in "open that mailbox" is followed by "mailbox".</summary>
    public static IReadOnlyList<string> WordsAfter(string command, FoundPronoun pronoun) =>
        Word().Matches(command[pronoun.End..]).Select(m => m.Value.ToLowerInvariant()).ToList();

    /// <summary>Whether the text names the candidate by any of its nouns, as whole words.</summary>
    public static bool Names(string lowerText, PronounCandidate candidate) =>
        candidate.Nouns.Any(n => Regex.IsMatch(lowerText, $@"\b{Regex.Escape(n.ToLowerInvariant())}\b"));
}
