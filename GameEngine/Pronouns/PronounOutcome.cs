using Model.Item;

namespace GameEngine.Pronouns;

/// <summary>What the engine does with the command once the resolver has answered.</summary>
public enum PronounHandling
{
    /// <summary>
    ///     Every pronoun is settled: replaced with its object, or deliberately left as typed ("I knew it"). The
    ///     engine's last-noun substitution (<c>ItProcessor</c>) must not touch the command.
    /// </summary>
    Settled,

    /// <summary>The command's only pronoun needs asking about: the existing "What item are you referring to?".</summary>
    AskWhich,

    /// <summary>The player has to say it another way: one of two or more pronouns is unclear, or means several things.</summary>
    DontKnow
}

/// <summary>The command to carry on with, and how the engine handles it.</summary>
/// <param name="Command">The command, with every pronoun that names an object replaced by its noun.</param>
/// <param name="Handling">See <see cref="PronounHandling" />.</param>
/// <param name="UnclearWord">For <see cref="PronounHandling.DontKnow" />, the word the player is told about.</param>
/// <param name="Meanings">For <see cref="PronounHandling.Settled" />, the objects behind the pronouns.</param>
public sealed record PronounOutcome(string Command, PronounHandling Handling, string? UnclearWord = null,
    PronounMeanings? Meanings = null)
{
    /// <summary>The engine's answer for <see cref="PronounHandling.DontKnow" />.</summary>
    public string DontKnowMessage => Specify(UnclearWord!);

    public static string Specify(string word) => $"You'll have to specify what you mean by \"{word}\".\n";

    /// <summary>
    ///     Applies the resolver's answers to the command. A pronoun is replaced only by the noun the game knows its
    ///     object by, and only the pronoun itself (the 's of "it's" stays).
    /// </summary>
    public static PronounOutcome From(PronounQuery query, IReadOnlyList<SlotResolution> answers)
    {
        var found = PronounSlots.Find(query.Command);
        if (found.Count != answers.Count)
            throw new ArgumentException($"{answers.Count} answers for {found.Count} pronouns.", nameof(answers));

        var asked = found.Zip(answers).FirstOrDefault(x => x.Second.Kind == ResolutionKind.Ask).First;
        if (asked is not null)
            return found.Count == 1 && asked.Word == "it"
                ? new PronounOutcome(query.Command, PronounHandling.AskWhich)
                : new PronounOutcome(query.Command, PronounHandling.DontKnow, asked.Word);

        var command = query.Command;
        foreach (var (pronoun, answer) in found.Zip(answers).Reverse())
        {
            if (answer.Kind != ResolutionKind.Objects)
                continue;

            var nouns = answer.Objects
                .Select(id => query.Candidates.Single(c => c.Id == id).Noun)
                .ToList();
            var end = pronoun.Start + pronoun.Word.Length;
            command = command[..pronoun.Start] + string.Join(" and ", nouns) + command[end..];
        }

        return new PronounOutcome(command, PronounHandling.Settled, Meanings: MeaningsOf(query, found.Zip(answers)));
    }

    private static PronounMeanings MeaningsOf(PronounQuery query, IEnumerable<(FoundPronoun, SlotResolution)> answers) =>
        new(query.Command, answers
            .Where(a => a.Item2.Objects.Count > 0)
            .GroupBy(a => a.Item1.Word, a => a.Item2.Objects)
            .ToDictionary(word => word.Key, IReadOnlyList<IItem> (word) => word
                .SelectMany(ids => ids)
                .Distinct()
                .Select(id => query.Candidates.Single(c => c.Id == id).Item)
                .OfType<IItem>()
                .ToList()));
}
