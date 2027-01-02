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
///     The player in the world: what they carry, where they are, whether they can see, their score, and who
///     else is acting. This is the part of the context that items and rooms use.
/// </summary>
public interface IPlayerState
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
    ///     Represents adventurer's current score.
    /// </summary>
    int Score { get; }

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
    /// Generates a description of the items located in a specific area within the game's environment.
    /// </summary>
    /// <param name="locationName">The name of the location where the items are being described.</param>
    /// <param name="location">The location object representing the area where the items are to be described. Can be null if no specific location is provided.</param>
    /// <returns>A string containing a detailed description of the items in the specified location.</returns>
    string ItemListDescription(string locationName, ILocation? location);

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
