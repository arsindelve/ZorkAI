using System.Text.Json;
using System.Text.RegularExpressions;

namespace IntegrationTests.Pronouns;

/// <summary>
///     One turn of the pronoun corpus: what the player had just seen, what they typed, the objects the word could
///     stand for, and the right answer for every pronoun in the command. See <c>Pronouns/README.md</c>.
/// </summary>
public sealed record PronounCase(
    string Id,
    string Source,
    string Game,
    IReadOnlyList<string> Categories,
    string? Player,
    int? Turn,
    string? Scene,
    IReadOnlyList<PronounTurn> Earlier,
    string PreviousCommand,
    string PreviousResponse,
    string Command,
    string? LastActedOn,
    IReadOnlyList<PronounCandidate> Candidates,
    IReadOnlyList<PronounSlot> Slots)
{
    public bool IsReal => Source == "real";

    /// <summary>The case id, so NUnit names each test after its case.</summary>
    public override string ToString() => Id;
}

/// <summary>A turn before the previous one: the command and the game's reply.</summary>
public sealed record PronounTurn(string Command, string Response);

/// <summary>An object in scope on that turn.</summary>
/// <param name="Id">The object's id: what an answer names.</param>
/// <param name="Nouns">Every noun the game accepts for it, lower case.</param>
/// <param name="Description">How the object is described to a resolver.</param>
/// <param name="Animate">A creature or person: the only candidates for "him" and "her".</param>
/// <param name="Plural">One thing that is plural (candles, boards): a single answer for "them" or "those".</param>
public sealed record PronounCandidate(
    string Id,
    string Name,
    IReadOnlyList<string> Nouns,
    string Description,
    bool Animate,
    bool Plural);

/// <summary>A pronoun in the command, and the answers that are right for it.</summary>
/// <param name="Index">The word's position in the command, counting every word from 0.</param>
/// <param name="Word">The pronoun, lower case, without a contraction (<c>that's</c> is <c>that</c>).</param>
/// <param name="Start">Where the word starts in <see cref="PronounCase.Command" />.</param>
/// <param name="Accept">
///     Every right answer: a candidate id, several ids joined by <c>+</c> for a set ("them" for the sword and the
///     shield is <c>shield+sword</c>, sorted), <c>LEAVE</c> when the word must be left as typed, or <c>*</c> when
///     any harmless outcome will do (the player is not making sense).
/// </param>
/// <param name="Strict">
///     The answer must be one of <see cref="Accept" />. When false (every real case), leaving the word or asking
///     about it is a safe miss, and only naming a wrong object fails.
/// </param>
/// <param name="LabelSource">Who decided the answer: see the README.</param>
public sealed record PronounSlot(
    int Index,
    string Word,
    int Start,
    IReadOnlyList<string> Accept,
    bool Strict,
    string LabelSource,
    string? Label = null,
    string? Note = null)
{
    public const string Leave = "LEAVE";
    public const string Any = "*";
}

/// <summary>Loads the corpus files copied next to the test assembly.</summary>
public static class PronounCorpus
{
    public const string RealFile = "real-zork1.json";
    public const string SyntheticFile = "synthetic.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private static readonly Lazy<IReadOnlyList<PronounCase>> RealCases = new(() => Load(RealFile));
    private static readonly Lazy<IReadOnlyList<PronounCase>> SyntheticCases = new(() => Load(SyntheticFile));

    public static string Directory => Path.Combine(AppContext.BaseDirectory, "Pronouns", "Corpus");

    /// <summary>Real player turns from production Zork I, labelled by people (see the README).</summary>
    public static IReadOnlyList<PronounCase> Real => RealCases.Value;

    /// <summary>Constructed cases, one family per known trap, with exact answers.</summary>
    public static IReadOnlyList<PronounCase> Synthetic => SyntheticCases.Value;

    public static IEnumerable<PronounCase> All => Synthetic.Concat(Real);

    private static IReadOnlyList<PronounCase> Load(string file) =>
        JsonSerializer.Deserialize<List<PronounCase>>(File.ReadAllText(Path.Combine(Directory, file)), Options)
        ?? throw new InvalidDataException($"{file} is empty.");
}

/// <summary>A pronoun found in a command.</summary>
public sealed record FoundSlot(int Index, string Word, int Start, int End);

/// <summary>
///     Finds the words a resolver has to decide about, and the bits of the command around them. The corpus files
///     were built with the same rules, and <see cref="PronounCorpusIntegrityTests" /> holds the two together.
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
    public static IReadOnlyList<FoundSlot> Find(string command) =>
        Word().Matches(command)
            .Select((m, i) => (m, i, word: m.Value.ToLowerInvariant().Split('\'')[0]))
            .Where(x => Pronouns.Contains(x.word))
            .Select(x => new FoundSlot(x.i, x.word, x.m.Index, x.m.Index + x.m.Length))
            .ToList();

    /// <summary>The command with the word in brackets: <c>open [it] with the key</c>.</summary>
    public static string Marked(string command, FoundSlot slot) =>
        $"{command[..slot.Start]}[{command[slot.Start..slot.End]}]{command[slot.End..]}";

    /// <summary>
    ///     The rest of the word's own clause, lower case and without the word: clauses end at "and", "then", a comma,
    ///     a full stop or a semicolon.
    /// </summary>
    public static string ClauseOf(string command, FoundSlot slot)
    {
        var lower = command.ToLowerInvariant();
        var bounds = new List<int> { 0 };
        bounds.AddRange(ClauseBreak().Matches(lower).Select(m => m.Index + m.Length));
        bounds.Add(command.Length);
        for (var i = 0; i + 1 < bounds.Count; i++)
            if (bounds[i] <= slot.Start && slot.Start < bounds[i + 1])
                return $"{lower[bounds[i]..slot.Start]} {lower[slot.End..bounds[i + 1]]}";
        return "";
    }

    /// <summary>The words after the pronoun, lower case: "that" in "open that mailbox" is followed by "mailbox".</summary>
    public static IReadOnlyList<string> WordsAfter(string command, FoundSlot slot) =>
        Word().Matches(command[slot.End..]).Select(m => m.Value.ToLowerInvariant()).ToList();

    /// <summary>Whether the text names the candidate by any of its nouns, as whole words.</summary>
    public static bool Names(string lowerText, PronounCandidate candidate) =>
        candidate.Nouns.Any(n => Regex.IsMatch(lowerText, $@"\b{Regex.Escape(n.ToLowerInvariant())}\b"));
}
