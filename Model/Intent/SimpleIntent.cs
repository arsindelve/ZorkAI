namespace Model.Intent;

/// <summary>
///     The parser has reasonable confidence that this is a simple VERB/NOUN intent such as "take leaflet"
///     or "open the mailbox"
/// </summary>
public record SimpleIntent : IntentBase
{
    public string? OriginalInput { get; set; }

    public required string Verb { get; init; }

    public required string? Noun { get; init; }

    /// <summary>
    ///     The noun as the parser gave it, when words of its own were taken off to leave <see cref="Noun" /> (the
    ///     player's "seat" came back as "pilot seat"). The engine, which knows what is here, puts them back when the
    ///     player's word alone names nothing. Null when nothing was taken off.
    /// </summary>
    public string? NounAsParsed { get; init; }

    public string? Adverb { get; init; }

    public string? Adjective { get; set; }

    public bool MatchNoun(string[] nouns)
    {
        return nouns.Any(s => s.Equals(Noun, StringComparison.InvariantCultureIgnoreCase));
    }

    public bool MatchNounAndAdjective(string[] nouns)
    {
        if (string.IsNullOrEmpty(Adjective))
            return MatchNoun(nouns);

        return nouns.Any(s => s.Equals($"{Adjective} {Noun}", StringComparison.InvariantCultureIgnoreCase));
    }

    public bool MatchVerb(string[] verbs)
    {
        return verbs.Any(s => s.Equals(Verb, StringComparison.InvariantCultureIgnoreCase));
    }

    public override string ToString()
    {
        return $"Verb: {Verb}, Noun: {Noun}";
    }

    public bool Match(string[] verbs, string[] nounsForMatching)
    {
        return MatchNoun(nounsForMatching) && MatchVerb(verbs);
    }
}