using System.Text.Json.Serialization;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Intent;
using Model.Interaction;
using Model.Item;
using Model.Location;
using Model.Movement;
using Utilities;

namespace Model.Interface;

/// <summary>
///     The points in a turn where a game's context gets a say: before the command, at the start and end of the
///     turn, and the two ways it can cut a turn short (a forced event, a death).
/// </summary>
public interface ITurnHooks
{
    /// <summary>
    ///     Gives a game-specific context the chance to fully handle the player's raw command before
    ///     normal parsing and turn processing. Return the response string to short-circuit the turn,
    ///     or null to let the engine process the command normally.
    /// </summary>
    /// <remarks>
    ///     Used by Zork's spirit (DEAD) state, which overrides most verbs with canned "you are a
    ///     ghost" responses while still letting movement and resurrection fall through (issue #17).
    /// </remarks>
    /// <param name="input">The raw, unparsed player input.</param>
    /// <returns>A response that fully handles the turn, or null to continue normal processing.</returns>
    string? InterceptPlayerCommand(string? input);

    /// <summary>
    ///     Does the context need to do any processing at the beginning of the turn?
    /// </summary>
    /// <returns>Text to prepend to the response, if any. </returns>
    string? ProcessBeginningOfTurn();

    /// <summary>
    ///     Resets one-shot, per-turn actor-suppression flags (e.g. Planetfall's
    ///     <c>FloydShouldNotActThisTurn</c>) that must be cleared at the start of every turn, including
    ///     "free" global commands (issue #354) that skip the rest of <see cref="ProcessBeginningOfTurn" />.
    ///     Actor processing always runs, even for free commands, so any one-shot flag it consumes must
    ///     always get reset too, or it leaks across consecutive free commands and suppresses an actor for
    ///     longer than intended.
    /// </summary>
    void ResetPerTurnActorFlags();

    /// <summary>
    ///     See if the context needs to do any processing at the end of the turn. Append the output, if any
    /// </summary>
    /// <returns></returns>
    string? ProcessEndOfTurn();

    /// <summary>
    ///     When set, signals that the player has died and the game should restart.
    ///     The GameEngine checks this after ProcessBeginningOfTurn and handles the restart.
    /// </summary>
    DeathInteractionResult? PendingDeath { get; set; }

    /// <summary>
    ///     When set, signals that a scheduled event (e.g. Planetfall's forced sleep) consumed this
    ///     turn during <see cref="ProcessBeginningOfTurn"/>, before the player's own command could
    ///     run against current state. The GameEngine checks this immediately after
    ///     ProcessBeginningOfTurn and, if set, short-circuits the turn - returning just the
    ///     ProcessBeginningOfTurn narration plus the (unchanged) current location description -
    ///     instead of executing the player's original command against state that event already
    ///     mutated. The player's command is not queued; it must be retried next turn.
    /// </summary>
    bool TurnConsumedByForcedEvent { get; set; }
}
