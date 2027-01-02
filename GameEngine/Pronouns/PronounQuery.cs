using Model.Item;

namespace GameEngine.Pronouns;

/// <summary>An object a pronoun could stand for.</summary>
/// <param name="Id">A short id, unique in the query: what an answer names.</param>
/// <param name="Name">The object's name.</param>
/// <param name="Nouns">Every noun the game accepts for it, lower case.</param>
/// <param name="Description">How the object is described to the resolver.</param>
/// <param name="Animate">A creature or person: the only candidates for "him" and "her".</param>
/// <param name="Item">The object itself; null for scenery and other words no item backs.</param>
public sealed record PronounCandidate(
    string Id,
    string Name,
    IReadOnlyList<string> Nouns,
    string Description,
    bool Animate,
    IItem? Item = null)
{
    /// <summary>
    ///     What the pronoun is replaced with: the name, when the game accepts it as a noun, else the first noun. Not
    ///     the longest: the sword's longest noun is "glamdring".
    /// </summary>
    public string Noun =>
        Nouns.FirstOrDefault(n => n.Equals(Name, StringComparison.OrdinalIgnoreCase)) ?? Nouns.FirstOrDefault() ?? Name;
}

/// <summary>Everything the resolver is told about one command.</summary>
/// <param name="Command">What the player typed.</param>
/// <param name="PreviousCommand">The command before it, if any.</param>
/// <param name="PreviousResponse">The game's reply to that command, if any.</param>
/// <param name="Candidates">The objects in scope.</param>
/// <param name="LastActedOn">The id of the candidate the game last handled, if it is one of them.</param>
/// <param name="ShownInside">
///     The ids of the candidates that are inside the one the game last handled and that its reply named: the lunch
///     and the garlic, after "Opening the brown sack reveals a lunch, and a clove of garlic."
/// </param>
public sealed record PronounQuery(
    string Command,
    string? PreviousCommand,
    string? PreviousResponse,
    IReadOnlyList<PronounCandidate> Candidates,
    string? LastActedOn,
    IReadOnlyList<string>? ShownInside = null);

public enum ResolutionKind
{
    /// <summary>Replace the word with these objects.</summary>
    Objects,

    /// <summary>Leave the word as the player typed it.</summary>
    Leave,

    /// <summary>Ask the player what the word means.</summary>
    Ask
}

/// <summary>The resolver's answer for one pronoun, and why it gave it.</summary>
public sealed record SlotResolution(ResolutionKind Kind, IReadOnlyList<string> Objects, string Why)
{
    public const string LeaveValue = "LEAVE";
    public const string AskValue = "ASK";

    public static SlotResolution Leave(string why) => new(ResolutionKind.Leave, [], why);

    public static SlotResolution Ask(string why) => new(ResolutionKind.Ask, [], why);

    public static SlotResolution Of(IEnumerable<string> objects, string why) =>
        new(ResolutionKind.Objects, objects.Order(StringComparer.Ordinal).ToList(), why);

    /// <summary>The answer in short: <c>sword</c>, <c>shield+sword</c>, <c>LEAVE</c> or <c>ASK</c>.</summary>
    public string Value => Kind switch
    {
        ResolutionKind.Objects => string.Join("+", Objects),
        ResolutionKind.Leave => LeaveValue,
        _ => AskValue
    };
}
