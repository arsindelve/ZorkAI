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
///     What the engine remembers from one turn to the next: the last command and reply, the question it is
///     waiting on, and the turn log's bookkeeping. Games do not read these; the turn pipeline does.
/// </summary>
public interface ITurnMemory
{
    public LimitedStack<string> Inputs { get; set; }

    /// <summary>
    ///     Gets or sets the last noun in the game context.
    /// </summary>
    /// <remarks>
    ///     This property represents the last mentioned noun in the game context.
    ///     It is commonly used to refer to the previous mentioned object.
    /// </remarks>
    string LastNoun { get; set; }

    /// <summary>
    ///     Tracks the last player input for pronoun resolution.
    /// </summary>
    /// <remarks>
    ///     Used to resolve pronouns like "it" that may refer to nouns in the player's
    ///     previous command (e.g., "take lamp" followed by "turn it on").
    /// </remarks>
    string? LastInput { get; set; }

    /// <summary>
    ///     Identifies the room (its type's full name, not its display name: several rooms share a name,
    ///     like Zork's "Frigid River") the player was in when the last real command started. Free
    ///     commands (look, inventory, score) and system commands leave it alone. If the player is
    ///     somewhere else now, they have moved since, however it was phrased ("north", "go to the
    ///     kitchen", "climb through the window"). Null when unknown, e.g. in a save from before it existed.
    /// </summary>
    string? LastInputLocationKey { get; set; }

    /// <summary>
    ///     Tracks the last game response for pronoun resolution.
    /// </summary>
    /// <remarks>
    ///     Used to resolve pronouns like "it" that may refer to nouns mentioned
    ///     in the game's previous response.
    /// </remarks>
    string? LastResponse { get; set; }

    /// <summary>
    ///     Monotonically increasing counter, incremented once per top-level GameEngine.GetResponse()
    ///     call regardless of whether the command was a "free" command that leaves Moves unchanged
    ///     (issue #354). See <see cref="Moves" /> - persistence layers needing a per-turn-unique value
    ///     should use this instead of Moves.
    /// </summary>
    long RequestSequence { get; set; }

    /// <summary>
    ///     A serializable snapshot of an in-flight "which one do you mean?" disambiguation prompt, or null
    ///     when no prompt is pending. Lives on the Context (rather than only in an in-memory engine field)
    ///     so it round-trips through the save/restore boundary: in the stateless deployment the engine is
    ///     rebuilt every request, so without this the pending prompt is lost between the turn that asks the
    ///     question and the turn that carries the answer, and the answer is mis-parsed as a fresh command
    ///     (issue #472). The engine rebuilds the pending processor from this on restore.
    /// </summary>
    PendingDisambiguation? PendingDisambiguation { get; set; }

    /// <summary>
    ///     The original command awaiting a noun after an "it" could not be resolved and the
    ///     engine asked "What item are you referring to?" (e.g. <c>"take it"</c>), or null when no such
    ///     clarification is pending. Persisted on the Context for the same reason as
    ///     <see cref="PendingDisambiguation" /> — the "it"-clarification path uses the identical in-memory
    ///     processor mechanism and was broken by the same stateless-deployment gap (issue #472).
    /// </summary>
    string? PendingClarificationCommand { get; set; }

    /// <summary>
    ///     The player's last few turns (input, response, whether the response was AI-generated), oldest
    ///     first, which the narrator receives as context. Lives on the Context, not the engine, so it is
    ///     saved with the session: the web game builds a new engine for every request.
    /// </summary>
    List<(string Input, string Output, bool WasGenerated)> RecentTurns { get; set; }

    /// <summary>
    ///     The id under which this game's turns are written to the Turns log. Persisted for the same
    ///     reason as <see cref="RecentTurns" />, so one game logs under one id across web requests.
    /// </summary>
    string TurnLogSessionId { get; set; }
}
