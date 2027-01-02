namespace GameEngine.Turn;

/// <summary>
///     How a step ends the turn.
/// </summary>
/// <param name="Message">What to show the player.</param>
/// <param name="CountsAsTurn">True: actors act and the turn's end is processed. False: nothing else happens.</param>
/// <param name="SkipSurvivalClock">With <paramref name="CountsAsTurn" />: actors act, but the context's end-of-turn clock does not tick.</param>
internal sealed record TurnResult(string? Message, bool CountsAsTurn, bool SkipSurvivalClock = false)
{
    /// <summary>Ends the turn with no actor or end-of-turn processing.</summary>
    public static TurnResult NotATurn(string? message) => new(message, false);

    /// <summary>Ends the turn; actors act, and the clock ticks unless told otherwise.</summary>
    public static TurnResult Turn(string? message, bool skipSurvivalClock = false) =>
        new(message, true, skipSurvivalClock);
}

/// <summary>One stage of a turn. Null means "not mine, carry on to the next step".</summary>
internal interface ITurnStep
{
    Task<TurnResult?> Run(TurnState turn);
}
