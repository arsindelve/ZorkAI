using Model.Movement;

namespace Model;

/// <summary>
///     Repairs for a parser answer that dropped something the player typed (a noun, a preposition, what they
///     meant to board) or added something they didn't. Each one reads the player's own words to put it right.
/// </summary>
internal static class PlayerWordRecovery
{
    /// <summary>
    ///     Issue #580. Reads the object of an "enter &lt;thing&gt;" / "exit &lt;thing&gt;" command out of
    ///     the player's own input, for the turns where the AI parser bucketed it as a bare directional
    ///     move and tagged no &lt;noun&gt; at all. Returns null when there was no object to recover.
    /// </summary>
    /// <remarks>
    ///     Keyed off the player's LEADING word rather than the &lt;verb&gt; tag, because this shape is
    ///     precisely the one where the model has stopped describing the command as a verb plus an
    ///     object - it may tag the direction word as the verb, or emit no verb at all.
    ///     <para>
    ///         A recovered noun that is itself a direction is discarded: "go in" and "out" name no
    ///         object, and handing one to <c>MoveEngine</c> would have it hunt the room for an item
    ///         called "in". Everything else is still checked against what is actually in scope there
    ///         before it can change the turn, so the worst this can do is recover a word that resolves
    ///         to nothing and leave the refusal exactly as it was.
    ///     </para>
    /// </remarks>
    internal static string? RecoverBoardingNounFromInput(string? originalInput)
    {
        var leadingWord = originalInput?
            .Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();

        if (string.IsNullOrEmpty(leadingWord))
            return null;

        var recovered = RecoverNounFromInput(originalInput, leadingWord)?.Noun;

        return DirectionParser.ParseDirection(recovered) == Direction.Unknown ? recovered : null;
    }

    // Issue #538. The prepositions a player can realistically use to join two nouns in a command.
    // Matched whole-word, so this is only ever used to read the preposition back out of the player's
    // own sentence when the AI parser failed to tag it — never to decide whether a command is valid.
    private static readonly string[] KnownPrepositions =
    [
        "underneath", "throughout", "through", "between", "beneath", "against", "towards", "outside",
        "inside", "beside", "behind", "across", "around", "toward", "under", "using", "above", "along",
        "about", "after", "onto", "into", "over", "with", "from", "down", "upon", "past", "off", "out",
        "for", "at", "by", "in", "on", "to", "up"
    ];

    internal static readonly char[] WordSeparators = [' ', '\t', '\r', '\n', ',', '.', ';', ':', '!', '?', '"', '\''];

    /// <summary>
    ///     Issue #538. Reads the preposition that joins the two nouns out of the player's original
    ///     input, for the turns where the AI parser omitted the &lt;preposition&gt; tag. Returns null
    ///     when the player used no preposition at all ("unlock door key"), leaving the caller's
    ///     historical "with" default in place.
    /// </summary>
    /// <remarks>
    ///     The search runs BACKWARDS from the second noun so it finds the preposition that actually
    ///     binds the pair rather than any earlier one in the sentence ("with the pliers, slide the card
    ///     through the slot" is "through", not "with"). Index 0 is excluded because that position is
    ///     the verb, not a connector.
    /// </remarks>
    internal static string? RecoverPrepositionFromInput(string? originalInput, string secondNoun)
    {
        if (string.IsNullOrWhiteSpace(originalInput))
            return null;

        var words = originalInput
            .Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.ToLowerInvariant())
            .ToList();

        // Start just before the second noun where we can find it. The model sometimes normalizes or
        // re-words a noun, in which case we fall back to scanning from the end of the sentence.
        var startIndex = words.Count - 1;
        var headOfSecondNoun = secondNoun
            .Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault()?.ToLowerInvariant();

        if (!string.IsNullOrEmpty(headOfSecondNoun))
        {
            var nounIndex = words.LastIndexOf(headOfSecondNoun);
            if (nounIndex > 0)
                startIndex = nounIndex - 1;
        }

        for (var i = startIndex; i >= 1; i--)
            if (KnownPrepositions.Contains(words[i]))
                return words[i];

        return null;
    }

    // Issue #538. Words that lead a noun phrase without being part of it; dropped when reading a noun
    // back out of the player's own sentence.
    private static readonly string[] Determiners =
        ["the", "a", "an", "my", "your", "his", "her", "their", "its", "some", "this", "that", "these", "those"];

    /// <summary>
    ///     Issue #538. Reads the object of the command out of the player's original input, for the
    ///     turns where the AI parser tagged an intent and a verb but no &lt;noun&gt; at all. Returns
    ///     null — leaving the historical <see cref="NullIntent" /> in place — when there is nothing
    ///     trustworthy to recover.
    /// </summary>
    /// <remarks>
    ///     Deliberately conservative on two counts, so this can only ever turn a dropped turn into a
    ///     working one and never change a turn that already worked:
    ///     <list type="bullet">
    ///         <item>
    ///             The tagged verb must actually appear in the input. The prompt asks the model to
    ///             normalize verbs ("turn on" -&gt; "activate", "put on" -&gt; "don"), and when it has
    ///             done so we cannot tell where the verb ends and the object begins — "turn on lamp"
    ///             would yield the nonsense noun "on lamp".
    ///         </item>
    ///         <item>
    ///             A genuinely object-less command ("jump") recovers nothing and stays a NullIntent.
    ///         </item>
    ///     </list>
    ///     A preposition is peeled off either end of the phrase and returned separately, so
    ///     "look under the rug" recovers the noun "rug" with the adverb "under", and "set dial to 42"
    ///     recovers "dial" with "to" — the shapes the handlers are actually written against.
    /// </remarks>
    internal static (string Noun, string? Preposition)? RecoverNounFromInput(string? originalInput, string verb)
    {
        if (string.IsNullOrWhiteSpace(originalInput) || string.IsNullOrWhiteSpace(verb))
            return null;

        var words = originalInput
            .Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.ToLowerInvariant())
            .ToList();

        var verbIndex = words.IndexOf(verb.Trim().ToLowerInvariant());
        if (verbIndex < 0)
            return null;

        var remainder = words.Skip(verbIndex + 1).ToList();

        string? preposition = null;

        // A phrase that OPENS with a preposition is modifying the verb ("look under the rug"), so the
        // preposition is the adverb and the noun is whatever follows it.
        remainder = DropLeadingDeterminers(remainder);
        if (remainder.Count > 1 && KnownPrepositions.Contains(remainder[0]))
        {
            preposition = remainder[0];
            remainder = DropLeadingDeterminers(remainder.Skip(1).ToList());
        }

        // A preposition LATER in the phrase begins a second argument ("set dial to 42"). The noun ends
        // there; the tail is still reachable through OriginalInput, which is what the handlers for
        // those commands read.
        var tailPreposition = remainder.FindIndex(KnownPrepositions.Contains);
        if (tailPreposition > 0)
        {
            preposition ??= remainder[tailPreposition];
            remainder = remainder.Take(tailPreposition).ToList();
        }

        return remainder.Count == 0 ? null : (string.Join(' ', remainder), preposition);
    }

    /// <summary>
    ///     The parser's own noun without its article, when <see cref="KeepPlayersWords" /> took more than that off
    ///     it; null when the two are the same noun.
    /// </summary>
    internal static string? NounAsParsed(string parsed, string kept)
    {
        var full = string.Join(' ', DropLeadingDeterminers(WordsKeepingApostrophes(parsed)));
        return full.Length == 0 || full.Equals(kept, StringComparison.OrdinalIgnoreCase) ? null : full;
    }

    private static readonly char[] SeparatorsButTheApostrophe = WordSeparators.Where(c => c != '\'').ToArray();

    /// <summary>The words of a phrase, each with the apostrophe inside it; quotation marks around a word come off.</summary>
    private static List<string> WordsKeepingApostrophes(string? phrase)
    {
        return (phrase ?? "")
            .Split(SeparatorsButTheApostrophe, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.Trim('\''))
            .Where(word => word.Length > 0)
            .ToList();
    }

    internal static List<string> DropLeadingDeterminers(List<string> words)
    {
        return words.SkipWhile(Determiners.Contains).ToList();
    }

    /// <summary>
    ///     Takes off the front of a noun what the player didn't put there. The model is shown the room description and
    ///     borrows its adjectives ("slot" comes back as "small slot", "the rainbow" as "solid rainbow"), and it sometimes
    ///     keeps the article ("a match"). No handler knows the object by that name, so the command does nothing.
    /// </summary>
    /// <remarks>
    ///     Only when the noun still ends in the player's own word. Otherwise the model has named the thing for them, as
    ///     in "press blue" for the blue button, and its adjectives say which one it means.
    /// </remarks>
    internal static string KeepPlayersWords(string noun, string? originalInput)
    {
        // An apostrophe is part of its word: "pilot's seat" is two words, and cut at the apostrophe it came back
        // as "pilot s seat", which names nothing.
        var words = WordsKeepingApostrophes(noun);
        var bare = DropLeadingDeterminers(words);
        if (bare.Count == 0)
            return noun;

        var typed = WordsKeepingApostrophes(originalInput).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (typed.Contains(bare[^1]))
            bare = bare.SkipWhile(word => !typed.Contains(word)).ToList();

        // Nothing came off: leave the noun's own punctuation alone.
        return bare.Count == words.Count ? noun : string.Join(' ', bare);
    }
}
