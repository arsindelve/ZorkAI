namespace GameEngine.Turn;

/// <summary>
///     Some rooms answer the raw, unparsed input: usually a single verb with no noun ("jump", "pray", "echo"),
///     or a phrase that does not lend itself to parsing. The room is given what the player typed, not the
///     pronoun-resolved command. An answer here counts as a turn.
/// </summary>
internal sealed class RoomRawInputStep(ITurnHost host) : ITurnStep
{
    public async Task<TurnResult?> Run(TurnState turn)
    {
        var roomAnswer = await host.Context.CurrentLocation.RespondToSpecificLocationInteraction(
            turn.Typed, host.Context, host.GenerationClient);

        if (!roomAnswer.InteractionHappened)
            return null;

        // IsFreeCommand was classified from raw input TEXT before we knew whether a location would
        // intercept it here - a location's raw interaction is never actually the free processor, so
        // an interaction that fires here is always a real turn, regardless of what the input text
        // happened to look like (e.g. LoudRoom's echo catch-all firing for the literal word "score").
        // If we skipped Context.ProcessBeginningOfTurn() based on that wrong early guess, run it now
        // - late beats never - before treating this as the real turn it actually is.
        //
        // Known ordering trade-off: RespondToSpecificLocationInteraction above has ALREADY run (and
        // any state it mutates has already happened) by the time this catches up, whereas on every
        // other path ProcessBeginningOfTurn() runs first. In practice this is inert -
        // the only unconditional-catch-all locations today (LoudRoom, InsideTheBarrow,
        // CryoAnteroomLocation) have no stateful side effects beyond their message - but a future
        // catch-all location with one would apply it before this turn's hazard check instead of
        // after. The visible outcome, a death here, is still handled correctly either way (see
        // FreeMetaCommandTests.PendingDeath_FromLateBeginningOfTurn_StillOverridesACatchAllLocationInteraction) -
        // the interaction's TEXT is discarded in favor of the death message - only a stateful side
        // effect could land "early".
        if (turn.IsFreeCommand)
        {
            turn.ContextPrepend = host.Context.ProcessBeginningOfTurn();

            if (PlayerDeath.BeforeTheCommand(host) is { } death)
                return death;
        }

        return TurnResult.Turn(roomAnswer.InteractionMessage);
    }
}
