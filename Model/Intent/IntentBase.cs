namespace Model.Intent;

/// <summary>
///     This class represents the response from the parser, after the user has typed their input,
///     indicating what the parser thinks the user wants to to do.
/// </summary>
public abstract record IntentBase
{
    public string? Message { get; init; }

    /// <summary>The objects the command's pronouns stand for; null when it had none, or nothing resolved them.</summary>
    public PronounMeanings? Pronouns { get; init; }
}