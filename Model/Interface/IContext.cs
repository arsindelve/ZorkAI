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
public interface IContext : ICanContainItems, IPlayerState, ITurnMemory, ITurnHooks
{
    /// <summary>
    /// Sometimes, a major event in the game will change the circumstances so drastically that we need to update the
    /// system prompt with this new information. For example, after the explosion of the Feinstein in Planetfall, we no
    /// longer want the AI to think the player is in space. 
    /// </summary>
    string SystemPromptAddendum { get; set; }

    [JsonIgnore] IGameEngine? Engine { get; set; }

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

    /// <summary>
    ///     Gets or sets the verbosity - how descriptive are we when we enter
    ///     a new location?
    /// </summary>
    Verbosity Verbosity { get; set; }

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
    ///     Allows game-specific contexts to provide a custom save game request.
    ///     For example, Planetfall can return a Floyd-specific request when Floyd is present.
    /// </summary>
    /// <param name="location">The current location description.</param>
    /// <returns>A custom Request for save game narration, or null to use the default AfterSaveGameRequest.</returns>
    Request? GetSaveGameRequest(string location);
}
