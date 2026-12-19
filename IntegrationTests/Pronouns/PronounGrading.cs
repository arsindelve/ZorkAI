namespace IntegrationTests.Pronouns;

/// <summary>
///     Anything that decides what a pronoun stands for, run against the corpus. The engine's resolver gets an
///     adapter that implements this; <see cref="JevTwoCallResolver" /> is the reference design.
/// </summary>
public interface IPronounCorpusResolver
{
    /// <summary>Names the resolver in test output and in its known-failures file.</summary>
    string Name { get; }

    /// <summary>
    ///     One answer per pronoun in <see cref="PronounCase.Command" />, in the order
    ///     <see cref="PronounSlots.Find" /> gives them.
    /// </summary>
    Task<IReadOnlyList<SlotResolution>> ResolveAsync(PronounCase pronounCase, CancellationToken cancellationToken);
}

public enum ResolutionKind
{
    /// <summary>Replace the word with these objects.</summary>
    Objects,

    /// <summary>Leave the word as the player typed it.</summary>
    Leave,

    /// <summary>Ask the player what the word means.</summary>
    Ask
}

/// <summary>A resolver's answer for one pronoun, and why it gave it.</summary>
public sealed record SlotResolution(ResolutionKind Kind, IReadOnlyList<string> Objects, string Why)
{
    public static SlotResolution Leave(string why) => new(ResolutionKind.Leave, [], why);

    public static SlotResolution Ask(string why) => new(ResolutionKind.Ask, [], why);

    public static SlotResolution Of(IEnumerable<string> objects, string why) =>
        new(ResolutionKind.Objects, objects.Order(StringComparer.Ordinal).ToList(), why);

    /// <summary>The answer in the corpus's own terms: <c>sword</c>, <c>shield+sword</c>, <c>LEAVE</c> or <c>ASK</c>.</summary>
    public string Value => Kind switch
    {
        ResolutionKind.Objects => string.Join("+", Objects),
        ResolutionKind.Leave => PronounSlot.Leave,
        _ => "ASK"
    };
}

public enum SlotGrade
{
    /// <summary>Named a right object.</summary>
    Correct,

    /// <summary>Left the word as typed, and that is right.</summary>
    LeftFine,

    /// <summary>Named an object that is wrong: the game acts on something the player did not mean.</summary>
    Harmful,

    /// <summary>Left the word as typed when it named an object.</summary>
    Missed,

    /// <summary>Asked the player about a word that named an object: safe, but not an answer.</summary>
    AskedUseful,

    /// <summary>Asked the player about a word that named nothing ("I knew it").</summary>
    AskedNeedless,

    /// <summary>The player was not making sense, and nothing harmful came of it.</summary>
    DontCare
}

public static class PronounGrading
{
    public static SlotGrade Grade(PronounSlot slot, SlotResolution answer)
    {
        if (slot.Accept.Contains(PronounSlot.Any))
            return SlotGrade.DontCare;

        var namesAnObject = slot.Accept.Any(a => a != PronounSlot.Leave);
        return answer.Kind switch
        {
            ResolutionKind.Objects => slot.Accept.Contains(answer.Value) ? SlotGrade.Correct : SlotGrade.Harmful,
            ResolutionKind.Leave => slot.Accept.Contains(PronounSlot.Leave) ? SlotGrade.LeftFine : SlotGrade.Missed,
            _ => namesAnObject ? SlotGrade.AskedUseful : SlotGrade.AskedNeedless
        };
    }

    /// <summary>
    ///     A harmful answer fails every case. A strict case also fails on anything but one of its answers; a real case
    ///     allows the safe misses (leaving the word, or asking about it), because its labels say what the word meant,
    ///     not that a resolver must always find it.
    /// </summary>
    public static bool Passes(PronounSlot slot, SlotGrade grade) => grade switch
    {
        SlotGrade.Harmful => false,
        SlotGrade.Missed or SlotGrade.AskedUseful or SlotGrade.AskedNeedless => !slot.Strict,
        _ => true
    };
}
