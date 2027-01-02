namespace Model;

/// <summary>
///     Words the games treat as one word. The originals declare their synonyms once, for the whole game
///     (zork1/gsyntax.zil and planetfall/syntax.zil, the SYNONYM lines), so FASTEN is TIE for every rope and INTO is
///     IN for every container. Here each handler used to list the words it happened to think of, so "tie the rope to
///     the railing" worked and "fasten" it did not, and "put in" worked where "put into" did not.
///     <para>
///     Every verb and preposition match goes through here (<see cref="Intent.SimpleIntent.MatchVerb" />,
///     <see cref="Intent.MultiNounIntent.MatchVerb" />, <see cref="Intent.MultiNounIntent.MatchPreposition" />): a
///     handler names one word of a group and answers to all of it. To teach the game a synonym, add it to its group;
///     do not add it to a handler.
///     </para>
///     <para>
///     A word is in one group at most, and only words that mean the same thing whatever they are done to are
///     grouped: SHUT is TURN in the original's grammar and CLOSE in this engine's, so it is in neither group here.
///     </para>
/// </summary>
public static class Vocabulary
{
    private static readonly string[][] VerbGroups =
    [
        ["put", "stuff", "insert", "place"],
        ["tie", "fasten", "secure", "attach"],
        ["untie", "unfasten", "unattach", "unhook"],
        ["turn", "set"],
        ["attack", "fight", "hurt", "injure", "hit", "kill", "murder", "slay", "dispatch"],
        ["give", "hand", "donate", "offer", "feed"],
        ["throw", "hurl", "chuck", "toss"],
        ["push", "press"],
        ["pull", "tug", "yank"],
        ["destroy", "damage", "break", "smash"],
        ["rub", "touch", "feel", "pat", "pet"],
        ["cut", "slice", "pierce"],
        ["pour", "spill"],
        ["fix", "repair", "patch", "glue"],
        ["oil", "lubricate", "grease"],
        ["raise", "lift"],
        ["jump", "leap"],
        ["smell", "sniff"],
        ["read", "skim"],
        ["wave", "brandish"],
        ["examine", "describe"],
        ["knock", "rap"],
        ["swim", "bathe", "wade"],
        ["yell", "scream", "shout"],
        ["walk", "go", "run", "proceed"]
    ];

    private static readonly string[][] PrepositionGroups =
    [
        ["with", "using"],
        ["in", "inside", "into"],
        ["on", "onto"],
        ["under", "underneath", "beneath", "below"],
        ["through", "thru"]
    ];

    private static readonly Dictionary<string, string[]> VerbGroupOf = ByWord(VerbGroups);
    private static readonly Dictionary<string, string[]> PrepositionGroupOf = ByWord(PrepositionGroups);

    /// <summary>Whether the two are the same verb, or verbs the games treat as one.</summary>
    public static bool SameVerb(string? one, string? other) => Same(VerbGroupOf, one, other);

    /// <summary>Whether the two are the same preposition, or prepositions the games treat as one.</summary>
    public static bool SamePreposition(string? one, string? other) => Same(PrepositionGroupOf, one, other);

    /// <summary>
    ///     The verb as a handler that switches on it should read it: lower case, and the first word of its group
    ///     when it has one ("insert" reads as "put"), so that a case for one word of a group answers to all of it.
    /// </summary>
    public static string VerbAsRead(string? verb) => AsRead(VerbGroupOf, verb);

    /// <summary>The preposition as a handler that switches on it should read it ("into" reads as "in").</summary>
    public static string PrepositionAsRead(string? preposition) => AsRead(PrepositionGroupOf, preposition);

    private static string AsRead(Dictionary<string, string[]> groupOf, string? word)
    {
        word = word?.ToLowerInvariant().Trim() ?? string.Empty;
        return groupOf.TryGetValue(word, out var group) ? group[0] : word;
    }

    private static bool Same(Dictionary<string, string[]> groupOf, string? one, string? other)
    {
        if (one is null || other is null)
            return false;

        one = one.Trim();
        other = other.Trim();
        return one.Equals(other, StringComparison.InvariantCultureIgnoreCase) ||
               (groupOf.TryGetValue(one, out var group) && group.Contains(other, StringComparer.OrdinalIgnoreCase));
    }

    private static Dictionary<string, string[]> ByWord(string[][] groups) =>
        groups.SelectMany(group => group.Select(word => (word, group)))
            .ToDictionary(pair => pair.word, pair => pair.group, StringComparer.OrdinalIgnoreCase);
}
