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
    public static readonly IReadOnlySet<string> Pronouns = PronounWords.All;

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
    ///     The rest of the word's own clause, lower case; clauses end at "and", "then", a comma, a full stop or a
    ///     semicolon. Without the pronoun and without the clause's verbs, which are not names: the word that opens the
    ///     clause, and the word that "it", "him" or "her" follows. "light it", "please light it" and "light the candles
    ///     with it" name no light, though "light" is one of the lantern's nouns; "shake the light until it rattles"
    ///     does. The word before "that" stays: in "kill the troll that is blocking the way" it is the troll.
    /// </summary>
    public static string ThingsNamedInClauseOf(string command, FoundPronoun pronoun)
    {
        var lower = command.ToLowerInvariant();
        var start = ClauseBreak().Matches(lower).Select(m => m.Index + m.Length).LastOrDefault(b => b <= pronoun.Start);
        var nextBreak = ClauseBreak().Match(lower, pronoun.End);
        var end = nextBreak.Success ? nextBreak.Index : lower.Length;

        var before = Word().Matches(lower[start..pronoun.Start]).Select(m => m.Value).ToList();
        if (before.Count > 0 && !Demonstratives.Contains(pronoun.Word))
            before.RemoveAt(before.Count - 1);
        if (before.Count > 0)
            before.RemoveAt(0);

        return $"{string.Join(' ', before)} {lower[pronoun.End..end]}";
    }

    /// <summary>The words after the pronoun, lower case: "that" in "open that mailbox" is followed by "mailbox".</summary>
    public static IReadOnlyList<string> WordsAfter(string command, FoundPronoun pronoun) =>
        Word().Matches(command[pronoun.End..]).Select(m => m.Value.ToLowerInvariant()).ToList();

    /// <summary>Whether the text names the candidate by any of its nouns, as whole words.</summary>
    public static bool Names(string lowerText, PronounCandidate candidate) =>
        candidate.Nouns.Any(n => Regex.IsMatch(lowerText, $@"\b{Regex.Escape(n.ToLowerInvariant())}\b"));
}
