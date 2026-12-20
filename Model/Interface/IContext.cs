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
///     The "context" is anything we need to know about the state of the game that is not
///     location or item state dependant. These include the score, number of moves, adventurer inventory...
///     stuff like that. This, along with the state of all objects and locations, (stored in the <see cref="Repository") />
///     encompasses everything we need to know to save and restore the game...i.e preserve the entire game state
/// </summary>
public interface IContext : ICanContainItems
{
    /// <summary>
    /// Retrieves items of the specified type from the adventurer's inventory.
    /// </summary>
    /// <typeparam name="T">The type of items to retrieve, where T implements IItem and has a parameterless constructor.</typeparam>
    /// <returns>A collection of items of the specified type.</returns>
    List<T> GetItems<T>();

    /// <summary>
    /// Determines whether the adventurer is carrying an item of the given type, including nested inside
    /// any container they carry or wear (the Patrol uniform pocket, a sack, and so on).
    /// </summary>
    /// <remarks>
    /// Prefer this over <see cref="ICanContainItems.HasItem{T}" /> when gating a player action on
    /// possession. HasItem is flat - top level of inventory only - so a pocketed item fails it and the
    /// action falls silently through to the narrator (issue #503). Use HasItem only when you genuinely
    /// mean "in your hands, not in a container".
    /// </remarks>
    /// <typeparam name="TItem">The type of item to look for.</typeparam>
    /// <returns>True if the item is carried, directly or nested; otherwise false.</returns>
    bool IsCarrying<TItem>() where TItem : IItem, new();

    /// <summary>
    /// Sometimes, a major event in the game will change the circumstances so drastically that we need to update the
    /// system prompt with this new information. For example, after the explosion of the Feinstein in Planetfall, we no
    /// longer want the AI to think the player is in space. 
    /// </summary>
    string SystemPromptAddendum { get; set; }

    /// <summary>
    ///     Represents adventurer's current score.
    /// </summary>
    int Score { get; }

    public LimitedStack<string> Inputs { get; set; }

    [JsonIgnore] IGameEngine? Engine { get; set; }

    /// <summary>
    ///     Gets or sets the last noun in the game context.
    /// </summary>
    /// <remarks>
    ///     This property represents the last mentioned noun in the game context.
    ///     It is commonly used to refer to the previous mentioned object.
    /// </remarks>
    string LastNoun { get; set; }

    /// <summary>
    ///     The set of nouns the player most recently referred to as a group — populated by "take all",
    ///     "drop all", "take/drop X and Y", or several consecutive individual takes/drops.
    /// </summary>
    /// <remarks>
    ///     This is the antecedent for the plural pronoun "them", which a single <see cref="LastNoun" />
    ///     string cannot represent. Without it, a command like "take all. drop them" dead-ends because
    ///     a collection of distinct singular items has no single plural noun to resolve against (issue #248).
    /// </remarks>
    List<string> LastNouns { get; set; }

    /// <summary>
    ///     The run of the other kind before <see cref="LastNouns" />, less what has been handled since: what the player
    ///     took and still has when they last dropped something, or what they dropped when they last took something.
    /// </summary>
    List<string> EarlierNouns { get; set; }

    /// <summary>What the player did to the <see cref="LastNouns" />: "take" or "drop".</summary>
    string LastNounsAction { get; set; }

    /// <summary>Drops from both runs whatever the player can no longer reach, after they have moved.</summary>
    void KeepAntecedentNouns(Func<string, bool> stillReachable);

    /// <summary>Ends both runs: the player has done something that is neither a take nor a drop.</summary>
    void ForgetAntecedentNouns();

    /// <summary>
    ///     Appends a noun to the <see cref="LastNouns" /> antecedent set (case-insensitive, de-duplicated).
    ///     Used as individual items are taken/dropped so a following "them" spans the whole run.
    ///     A different action ("take", "drop"), or the same one on another visit to a room, starts a new set.
    /// </summary>
    void RememberAntecedentNoun(string? noun, string action);

    /// <summary>
    ///     Replaces the <see cref="LastNouns" /> antecedent set wholesale (case-insensitive, de-duplicated),
    ///     ignoring empties. Used by batch take/drop ("take all", "take X and Y").
    /// </summary>
    void RememberAntecedentNouns(IEnumerable<string?> nouns, string action);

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
    ///     Gets or sets the current location in the game context.
    /// </summary>
    /// <remarks>
    ///     The current location represents the player's current position
    ///     in the game world.
    /// </remarks>
    ILocation CurrentLocation { get; set; }

    /// <summary>
    ///     Property that indicates whether the context has a light source.
    /// </summary>
    /// <returns>True if the context has a light source, false otherwise.</returns>
    /// <remarks>
    ///     This property checks if the context has any items that implement the <see cref="Model.Item.IAmALightSource" />
    ///     interface and are turned on.
    /// </remarks>
    bool HasLightSource { get; }

    /// <summary>
    ///     Gets the number of moves made by the adventurer.
    /// </summary>
    int Moves { get; set; }

    /// <summary>
    ///     Monotonically increasing counter, incremented once per top-level GameEngine.GetResponse()
    ///     call regardless of whether the command was a "free" command that leaves Moves unchanged
    ///     (issue #354). See <see cref="Moves" /> - persistence layers needing a per-turn-unique value
    ///     should use this instead of Moves.
    /// </summary>
    long RequestSequence { get; set; }

    /// <summary>
    ///     A reference to the "game", which can tell us constant, game specific
    ///     things like how to calculate score, starting location, etc.
    /// </summary>
    IInfocomGame Game { get; set; }

    /// <summary>
    ///     Gets or sets the name of the last saved game.
    /// </summary>
    /// <value>The name of the last saved game.</value>
    string? LastSaveGameName { get; set; }

    bool ItIsDarkHere { get; }

    /// <summary>
    ///     Represents a collection of currently-active turn-based actors in the game.
    /// </summary>
    public List<ITurnBasedActor> Actors { get; set; }

    /// <summary>
    ///     What is the total weight of everything we're carrying?
    /// </summary>
    int CarryingWeight { get; }

    /// <summary>
    ///     Gets or sets the verbosity - how descriptive are we when we enter
    ///     a new location?
    /// </summary>
    Verbosity Verbosity { get; set; }

    /// <summary>
    ///     Represents the current score of the adventurer.
    /// </summary>
    /// <remarks>
    ///     The score is used to keep track of the player's progress and achievements in the game.
    ///     It is an integer value and can be accessed through the "CurrentScore" property.
    /// </remarks>
    string CurrentScore { get; }

    /// <summary>
    ///     If the adventurer has moved from one location to another in the last turn, in which
    ///     direction did they travel to get there?
    /// </summary>
    Direction? LastMovementDirection { get; set; }

    /// <summary>
    ///     The name of the location the adventurer was in at the start of the most recent turn —
    ///     i.e. where they "came from". Lives on the context (rather than on the engine) so it is
    ///     serialized and restored, keeping the GET no-turn rehydrate path in parity with POST
    ///     (issue #250).
    /// </summary>
    string? PreviousLocationName { get; set; }

    /// <summary>
    ///     For debugging purposes, will list everything in inventory.
    /// </summary>
    /// <returns></returns>
    public string LogItems();

    void Take(IItem item);

    /// <summary>
    ///     Remove the item from the adventurer's inventory and put it in the current location.
    /// </summary>
    /// <param name="item"></param>
    void Drop(IItem item);

    /// <summary>
    ///     Remove the item from the adventurer's inventory and put it in the current location.
    /// </summary>
    void Drop<T>() where T : IItem, new();

    /// <summary>
    ///     Adds the specified number of points to the score.
    /// </summary>
    /// <param name="points">The number of points to add.</param>
    /// <returns>The updated score after adding the points.</returns>
    int AddPoints(int points);

    /// <summary>
    /// Processes a simple interaction intent within the context and generates an appropriate response.
    /// </summary>
    /// <param name="simpleInteraction">The simple interaction intent to be processed.</param>
    /// <param name="client">The client used for generation-related operations.</param>
    /// <param name="itemProcessorFactory">The factory used to process items associated with the interaction.</param>
    /// <returns>An <see cref="InteractionResult"/> containing the outcome of the interaction processing.</returns>
    Task<InteractionResult> RespondToSimpleInteraction(SimpleIntent simpleInteraction, IGenerationClient client,
        IItemProcessorFactory itemProcessorFactory);

    /// <summary>
    /// Generates a description of the items located in a specific area within the game's environment.
    /// </summary>
    /// <param name="locationName">The name of the location where the items are being described.</param>
    /// <param name="location">The location object representing the area where the items are to be described. Can be null if no specific location is provided.</param>
    /// <returns>A string containing a detailed description of the items in the specified location.</returns>
    string ItemListDescription(string locationName, ILocation? location);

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
    ///     Registers an actor with the game engine. Until the actor
    ///     is removed, it will act every turn.
    /// </summary>
    /// <param name="actor">The actor to be registered.</param>
    void RegisterActor(ITurnBasedActor actor);

    /// <summary>
    ///     Removes an actor from the game engine. Once removed,
    ///     the actor will no longer act every turn.
    /// </summary>
    /// <param name="actor">The actor to be removed.</param>
    void RemoveActor(ITurnBasedActor actor);

    /// <summary>
    ///     Removes an actor from the game engine. Once removed,
    ///     the actor will no longer act every turn.
    /// </summary>
    void RemoveActor<TActor>() where TActor : ITurnBasedActor;

    /// <summary>
    ///     See if the context needs to do any processing at the end of the turn. Append the output, if any
    /// </summary>
    /// <returns></returns>
    string? ProcessEndOfTurn();

    /// <summary>
    ///     Allows game-specific contexts to provide a custom save game request.
    ///     For example, Planetfall can return a Floyd-specific request when Floyd is present.
    /// </summary>
    /// <param name="location">The current location description.</param>
    /// <returns>A custom Request for save game narration, or null to use the default AfterSaveGameRequest.</returns>
    Request? GetSaveGameRequest(string location);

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
    ///     The original command awaiting a noun after an "it"/"them" pronoun could not be resolved and the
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

    /// <summary>
    ///     Gets the current death count. Override in game-specific contexts that track deaths.
    /// </summary>
    int GetDeathCount();

    /// <summary>
    ///     Sets the death count after a restart. Override in game-specific contexts that track deaths.
    /// </summary>
    void SetDeathCount(int count);

    /// <summary>
    /// Retrieves a list of available actions for items currently in the inventory.
    /// The actions are based on custom attributes associated with the item's
    /// implemented interfaces, defining applicable verbs for each item.
    /// </summary>
    /// <returns>
    /// A list of strings representing the available actions for each inventory item.
    /// Each action describes a verb-item combination, such as "take item" or "eat item".
    /// </returns>
    Dictionary<string, List<string>> GetAvailableActionsForInventory();
}