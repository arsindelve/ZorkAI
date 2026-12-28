using GameEngine.StaticCommand;
using Model.Interface;
using GameEngine.StaticCommand.Implementation;

namespace GameEngine.Turn;

/// <summary>
///     Everything from here on counts as a turn, unless it is a free command. This step works out which, then
///     lets the context have its say before the command runs (are we sleepy? hungry?).
/// </summary>
internal sealed class BeginTurnStep(ITurnHost host, AgainProcessor againProcessor) : ITurnStep
{
    public Task<TurnResult?> Run(TurnState turn) => Task.FromResult(Begin(turn));

    private TurnResult? Begin(TurnState turn)
    {
        // Determine up front whether this input resolves to a "free" global command - a
        // meta/informational verb (look, inventory, score, current time) that must never advance
        // Context.Moves or a time-based game's survival clock (issue #354). This has to be known
        // BEFORE Context.ProcessBeginningOfTurn() runs (which does exactly that), so it's computed
        // here rather than at the global-command step - the result is reused there instead of
        // being recomputed. Actor processing (chase scenes, countdown timers, Floyd, ...) still runs
        // for free commands further down - the world keeps moving even while the player just glances
        // at their status; only the player's own turn/survival-clock bookkeeping is skipped.
        //
        // "again"/"g" replays the previous command - the "again" step resolves that later, but we need
        // to know what it WILL resolve to now, so a replayed free command (e.g. "look" then "g")
        // classifies correctly too. Peeking is side-effect-free.
        var replayTarget = againProcessor.PeekReplayTarget(turn.Command!, host.Context);
        turn.EarlyGlobalIntent = host.Parser.DetermineGlobalIntentType(replayTarget ?? turn.Command);
        turn.IsFreeCommand = turn.EarlyGlobalIntent is GlobalCommandIntent { Command: IFreeGlobalCommand };

        // One-shot actor-suppression flags (e.g. Planetfall's FloydShouldNotActThisTurn) must reset
        // every turn regardless of IsFreeCommand: actor processing always runs, even for free
        // commands, so a flag it consumes must always get its one-shot reset too - otherwise it leaks
        // across consecutive free commands and suppresses an actor for longer than intended.
        host.Context.ResetPerTurnActorFlags();

        turn.ContextPrepend = turn.IsFreeCommand ? null : host.Context.ProcessBeginningOfTurn();

        // The player died during beginning-of-turn processing (e.g., hunger death).
        if (PlayerDeath.BeforeTheCommand(host) is { } death)
            return death;

        // Issue #355: a scheduled event (e.g. Planetfall's forced sleep) consumed this turn during
        // ProcessBeginningOfTurn, mutating state (dropping carried items, changing location) against
        // wherever the player was BEFORE their own command ran. Executing that command now - most
        // dangerously a movement command - would change CurrentLocation again, leaving the narration
        // and any side effects of the event stranded against a location the response never mentions
        // again. Short-circuit here, mirroring the death check above: report wherever the
        // player actually is instead of running their command, which is deferred to next turn. It still
        // counts as a turn, so the clock ticks and actors act, exactly as they would for any other.
        if (host.Context.TurnConsumedByForcedEvent)
        {
            host.Context.TurnConsumedByForcedEvent = false;
            return TurnResult.Turn(host.Context.CurrentLocation.GetDescription(host.Context));
        }

        return null;
    }
}
