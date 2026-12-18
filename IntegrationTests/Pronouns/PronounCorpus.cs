using System.Text.Json;
using GameEngine.Pronouns;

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
