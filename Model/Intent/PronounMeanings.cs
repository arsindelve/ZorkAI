using Model.Item;

namespace Model.Intent;

/// <summary>
///     What the pronouns in a command mean, as the pronoun resolver decided it. The command itself carries on with
///     nouns in their place ("drop it" becomes "drop card"), and a noun can fit several objects; this keeps the
///     objects themselves for whoever needs to know exactly which one the player meant.
/// </summary>
/// <param name="Command">The command with its pronouns still in it: "drop it".</param>
/// <param name="Objects">
///     The objects each pronoun stands for. A pronoun that stands for something no item backs (a wall) has an empty
///     list; one that stands for nothing ("with everything in it") is not here at all.
/// </param>
public sealed record PronounMeanings(string Command, IReadOnlyDictionary<string, IReadOnlyList<IItem>> Objects);
