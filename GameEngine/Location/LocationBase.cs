using Model.AIGeneration;
using Model.Interface;
using Model.Item;
using Model.Location;
using Model.Movement;
using Newtonsoft.Json;

namespace GameEngine.Location;

/// <summary>
///     The base class for all locations in the game.
/// </summary>
public abstract class LocationBase : ILocation, ICanContainItems
{
    public bool IsTransparent => false;

    [UsedImplicitly] public List<IItem> Items { get; set; } = new();

    public void RemoveItem(IItem item)
    {
        Items.Remove(item);
    }

    public virtual ICanContainItems? ForwardingContainer => null;

    /// <summary>
    /// Determines if there is an item within the location that matches the specified noun and adjective.
    /// </summary>
    /// <param name="noun">The noun to search for that identifies the item.</param>
    /// <param name="adjective">The adjective to match alongside the noun for further specificity.</param>
    /// <param name="lookInsideContainers">
    /// A flag indicating whether to include items within containers when performing the search.
    /// </param>
    /// <returns>
    /// A tuple containing a boolean indicating whether a matching item was found, and the matching item itself
    /// if one exists.
    /// </returns>
    public (bool HasItem, IItem? TheItem) HasMatchingNounAndAdjective(string? noun, string? adjective,
        bool lookInsideContainers = true)
    {
        if (string.IsNullOrEmpty(adjective))
            return HasMatchingNoun(noun, lookInsideContainers);

        foreach (var i in Items)
        {
            var result = i.HasMatchingNounAndAdjective(noun, adjective, lookInsideContainers);
            if (result.HasItem)
                return result;
        }

        return (false, null);
    }

    public virtual bool HaveRoomForItem(IItem item)
    {
        return true;
    }

    public string NoRoomMessage => string.Empty;

    public void OnItemPlacedHere(IItem item, IContext context)
    {
    }

    public void OnItemRemovedFromHere(IItem item, IContext context)
    {
    }

    /// <summary>
    /// Retrieves a list of available actions based on the items present in the location.
    /// </summary>
    /// <returns>
    /// A list of strings representing the actions that can be performed in the current location,
    /// determined by the applicable verbs associated with the items within the location and its subcontainers.
    /// </returns>
    public virtual Dictionary<string, List<string>> GetAvailableActionsInLocation()
    {
        // Exclude "drop" because this is in the location, thus we don't have the item to drop
        var items = GetAllItemsRecursively.Where(s => s is not IDoNotAppearInItemLists);
        return ApplicableVerbsAttribute.GetAvailableActions(items, "drop");
    }

    /// <summary>
    /// Retrieves a collection of all items contained within this location and, recursively, all items within any sub-containers.
    /// </summary>
    [JsonIgnore]
    public List<IItem> GetAllItemsRecursively
    {
        get
        {
            var result = new List<IItem>();
            foreach (var item in Items)
            {
                result.Add(item);
                if (item is ICanContainItems holder)
                    result.AddRange(holder.GetAllItemsRecursively);
            }

            return result;
        }
    }

    public int CalculateTotalSize()
    {
        // This makes no sense for locations.
        return 0;
    }

    public void ItemPlacedHere<T>() where T : IItem, new()
    {
        var item = Repository.GetItem<T>();
        ItemPlacedHere(item);
    }

    /// <summary>
    /// Handles the result message when an item is placed in the location.
    /// </summary>
    /// <param name="item">The item being placed in the location.</param>
    /// <param name="context">The context in which the placement is occurring.</param>
    /// <returns>
    /// A string representing the result of placing the item in the location, such as a status or descriptive message.
    /// </returns>
    public virtual string ItemPlacedHereResult(IItem item, IContext context)
    {
        return string.Empty;
    }

    /// <summary>
    /// By default, any item can be placed/dropped in any room.  
    /// </summary>
    public Type[] CanOnlyHoldTheseTypes => [];

    /// <summary>
    /// Generates an error message indicating that the attempted item cannot be placed in this location,
    /// as it does not match the allowed item types for this container.
    /// </summary>
    /// <param name="nameOfItemWeTriedToPlaceHere">
    /// The name of the item that was attempted to be placed.
    /// </param>
    /// <returns>
    /// A string containing the error message describing the mismatch between the item's type and
    /// the allowed types for this location.
    /// </returns>
    public virtual string CanOnlyHoldTheseTypesErrorMessage(string nameOfItemWeTriedToPlaceHere) => string.Empty;

    public void ItemPlacedHere(IItem item)
    {
        // No duplicates in any game, ever. 
        if (Items.Any(i => i.GetType() == item.GetType()))
            return;
        
        var oldLocation = item.CurrentLocation;
        oldLocation?.RemoveItem(item);
        item.CurrentLocation = this;
        Items.Add(item);
    }

    public string LogItems()
    {
        return string.Join(", ", Items.Select(item => item.GenericDescription(this).Trim()));
    }

    /// <summary>
    /// Tracks the number of times the location has been entered.
    /// </summary>
    [UsedImplicitly]
    public int VisitCount { get; set; }

    /// <summary>
    ///     This property represents a sub-location inside another location. It can be used to define a location
    ///     that exists within another location, such as a vehicle or a specific area within a larger space.
    /// </summary>
    public virtual ISubLocation? SubLocation { get; set; }

    public abstract string Name { get; }

    /// <summary>
    /// Opt-in EXTRA synonyms for naming this room as a travel destination (issue #268). Destination
    /// matching already includes the <see cref="Name"/> (matched on whole words), so override this only
    /// to ADD aliases not in the title — e.g. ["kitchen"] for a room titled "Mess Hall". Defaults to none.
    /// </summary>
    public virtual string[] NounsForMatching => [];

    /// <inheritdoc cref="ILocation.InsideOf" />
    public virtual string[] InsideOf => [];

    /// <summary>
    /// Determines if there is an item within the location that matches the specified noun.
    /// </summary>
    /// <param name="noun">The noun to search for that identifies the item.</param>
    /// <param name="lookInsideContainers">
    /// A flag indicating whether to include items within containers when performing the search.
    /// </param>
    /// <returns>
    /// A tuple containing a boolean indicating whether a matching item was found, and the matching item itself
    /// if one exists.
    /// </returns>
    public (bool HasItem, IItem? TheItem) HasMatchingNoun(string? noun, bool lookInsideContainers = true)
    {
        if (lookInsideContainers)
            foreach (var i in Items)
            {
                var result = i.HasMatchingNoun(noun, lookInsideContainers);
                if (result.HasItem)
                    return result;
            }

        return (false, null);
    }

    /// <summary>
    /// Executes actions or triggers events that occur after entering a specific location.
    /// </summary>
    /// <param name="context">The contextual information related to the game environment or player state.</param>
    /// <param name="previousLocation">The location from which the player is arriving.</param>
    /// <param name="generationClient">The client used for dynamically generating content or behavior.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result is a string
    /// which may describe information or outcomes from entering the location.
    /// </returns>
    public virtual Task<string> AfterEnterLocation(IContext context, ILocation previousLocation,
        IGenerationClient generationClient)
    {
        return Task.FromResult(string.Empty);
    }

    /// <summary>
    /// Handles behavior when leaving the current location to transition to a new location.
    /// </summary>
    /// <param name="context">The context in which the location change is occurring. This typically includes details about the actors and items involved.</param>
    /// <param name="newLocation">The location to which the transition is being made.</param>
    /// <param name="previousLocation">The location from which the transition is occurring.</param>
    public virtual void OnLeaveLocation(IContext context, ILocation newLocation, ILocation previousLocation)
    {
    }

    public virtual Task<InteractionResult> RespondToSpecificLocationInteraction(string? input, IContext context,
        IGenerationClient client)
    {
        return Task.FromResult<InteractionResult>(new NoVerbMatchInteractionResult
            { Noun = string.Empty, Verb = input! });
    }

    /// <summary>
    /// Performs actions or triggers responses specific to waiting in the current location context.
    /// </summary>
    /// <param name="context">The contextual information related to the current state and environment of the location.</param>
    public virtual void OnWaiting(IContext context)
    {
        // Default, no unique action. 
    }

    /// <summary>
    /// Executes functionality that should occur immediately before entering a location. Can be overridden by subclasses
    /// to implement location-specific behaviors.
    /// </summary>
    /// <param name="context">The context in which the location interaction is occurring, providing access to shared state and items.</param>
    /// <param name="previousLocation">The location being exited or transitioned from before entering this location.</param>
    /// <returns>A string message describing any events or outcomes triggered during the location transition.</returns>
    public virtual string BeforeEnterLocation(IContext context, ILocation previousLocation)
    {
        if (VisitCount == 0)
            OnFirstTimeEnterLocation(context);

        VisitCount++;

        return string.Empty;
    }

    /// <summary>
    /// Retrieves a list of possible exit directions from the current location based on the provided context.
    /// </summary>
    /// <param name="context">The context representing the current environment and state of the game.</param>
    /// <returns>
    /// A list of directions indicating the possible exits available from the current location.
    /// </returns>
    public List<Direction> Exits(IContext context)
    {
        return Map(context)
            .Where(s => s.Value.CanGo(context))
            .Select(s => s.Key)
            .ToList();
    }

    /// <summary>
    /// Generates a description of the current location based on the specified context and description mode.
    /// </summary>
    /// <param name="context">The context providing additional details about items and state within the location.</param>
    /// <param name="fullDescription">
    /// A flag indicating whether to include the full description, which combines the contextual details and item descriptions,
    /// or a brief description of the location.
    /// </param>
    /// <returns>
    /// A string representing the description of the current location, including sublocation details,
    /// context-based information, and item descriptions depending on the specified parameters.
    /// </returns>
    public virtual string GetDescription(IContext context, bool fullDescription = true)
    {
        var stringBuilder = new StringBuilder();
        stringBuilder.Append(Name);
        stringBuilder.AppendLine(SubLocation?.LocationDescription);

        if (fullDescription)
            stringBuilder.Append(GetContextBasedDescription(context));

        stringBuilder.Append(GetItemDescriptions());
        return stringBuilder.ToString();
    }

    public abstract void Init();

    public virtual string GetDescriptionForGeneration(IContext context)
    {
        return GetDescription(context);
    }

    /// <summary>
    ///     Inert, prose-only scenery for this room (issue #315): nouns the description mentions but
    ///     which have no backing game object. Override to declare a room's examinable-but-static
    ///     features so examining them describes the thing instead of the narrator falsely claiming it
    ///     isn't here. See <see cref="SceneryItem" />.
    /// </summary>
    protected virtual IReadOnlyList<SceneryItem> Scenery => [];

    /// <summary>
    ///     The scenery nouns this room recognises but which back no takeable item — the literal noun lists
    ///     its handlers <c>Match</c> on. Surfaced (read-only) so the engine's vocabulary harvest
    ///     (<see cref="Repository.GetNouns" />) can resolve them deterministically, WITHOUT the engine ever
    ///     naming a specific game's scenery. Defaults to the nouns already declared on <see cref="Scenery" />;
    ///     a room whose scenery nouns live in ad-hoc local lists (e.g. control-panel buttons) overrides this
    ///     to add them, keeping the declaration co-located with the handler that consumes it. Parser-vocabulary
    ///     only — this does not affect examine/take routing.
    /// </summary>
    public virtual IEnumerable<string> SceneryNouns => Scenery.SelectMany(s => s.Nouns);

    /// <summary>
    ///     We have parsed the user input and determined that we have a <see cref="SimpleIntent" /> corresponding
    ///     of a verb and a noun. Does that combination do anything in this location? The default implementation
    ///     of the base class checks each item in these locations and asks them if they provide any interaction. This
    ///     method will be frequently overriden in child locations.
    /// </summary>
    /// <param name="action">The action to examine. Can we do anything with it?</param>
    /// <param name="context">The current context, in case we need it during action processing.</param>
    /// <param name="client"></param>
    /// <param name="itemProcessorFactory"></param>
    /// <returns>InteractionResult that describes if and how the interaction took place.</returns>
    public virtual async Task<InteractionResult> RespondToSimpleInteraction(SimpleIntent action, IContext context,
        IGenerationClient client, IItemProcessorFactory itemProcessorFactory)
    {
        InteractionResult? result = null;

        foreach (var item in Items.ToList())
        {
            result = await item.RespondToSimpleInteraction(action, context, client, itemProcessorFactory);
            if (result is PositiveInteractionResult or NoVerbMatchInteractionResult)
                return result;
        }

        // Inert scenery (issue #315). Checked AFTER real items so a genuine object that shares a noun
        // always wins. Matching the noun makes the thing "present", so an unsupported verb yields a
        // NoVerbMatch ("you can't do that to it") — never the narrator's false "no such thing is here".
        var scenery = MatchScenery(action, context);
        if (scenery is not null)
        {
            if (action.MatchVerb(Verbs.ExamineVerbs))
                return new PositiveInteractionResult(scenery.ExaminationDescription);

            if (action.MatchVerb(Verbs.TakeVerbs))
                return new PositiveInteractionResult(scenery.TakeRefusal);

            return new NoVerbMatchInteractionResult { Verb = action.Verb, Noun = action.Noun };
        }

        return result ?? new NoNounMatchInteractionResult();
    }

    /// <summary>
    ///     The room's own scenery first, then the game's global scenery — walls, floor, ceiling, the
    ///     air, the player's own body — which answer everywhere. A room that has something particular
    ///     to say about its walls therefore always wins over the generic reply.
    /// </summary>
    /// <remarks>
    ///     See <see cref="ILocation.MatchScenery" /> for why this is a seam of its own rather than a few
    ///     lines inside <see cref="RespondToSimpleInteraction" />.
    /// </remarks>
    public SceneryItem? MatchScenery(SimpleIntent action, IContext context)
    {
        return Scenery.FirstOrDefault(s => action.MatchNounAndAdjective(s.Nouns))
               ?? context.Game.GlobalScenery.FirstOrDefault(s => action.MatchNounAndAdjective(s.Nouns));
    }

    /// <summary>
    /// Processes interactions involving multiple nouns within the context of the current location.
    /// </summary>
    /// <param name="action">The multi-noun intent specifying the nouns involved in the interaction.</param>
    /// <param name="context">The context within which the interaction takes place, including relevant environmental or state information.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The result is an <see cref="InteractionResult"/>
    /// indicating the outcome of the interaction or null if no valid interaction is found.
    /// </returns>
    public virtual Task<InteractionResult?> RespondToMultiNounInteraction(MultiNounIntent action, IContext context)
    {
        return Task.FromResult<InteractionResult?>(new NoNounMatchInteractionResult());
    }

    /// <summary>
    ///     We're trying to move in a direction. Return the <see cref="MovementParameters" /> object
    ///     that tells us if we can get there, and if so, where we end up. If there is no <see cref="MovementParameters" />
    ///     object corresponding to that location, then we cannot, by default, go that way (indicated by
    ///     a null response)
    /// </summary>
    /// <param name="direction">The direction we want to go from here. </param>
    /// <param name="context"></param>
    /// <returns>
    ///     A <see cref="MovementParameters" /> that describes our ability to move there, or null
    ///     if movement in that direction is always impossible
    /// </returns>
    public MovementParameters? Navigate(Direction direction, IContext context)
    {
        // Build the map once: Map(context) allocates a fresh dictionary (and its closures) on every
        // call, so the old ContainsKey-then-index form built it twice per Navigate.
        return Map(context).GetValueOrDefault(direction);
    }

    public Direction? DirectionGatedBy(IItem item, IContext context)
    {
        foreach (var (direction, movement) in Map(context))
            if (ReferenceEquals(movement.GatingItem, item))
                return direction;

        return null;
    }

    public bool HasItem<T>() where T : IItem, new()
    {
        return Items.Contains(Repository.GetItem<T>());
    }

    /// <summary>
    ///     The Map defines all the places the user can go from this location. It can also define
    ///     locations where we cannot go, but for which we want to provide a custom message such
    ///     as "The kitchen window is closed."
    /// </summary>
    /// <param name="context"></param>
    protected abstract Dictionary<Direction, MovementParameters> Map(IContext context);

    protected abstract string GetContextBasedDescription(IContext context);

    /// <summary>
    /// Executes custom logic when the location is entered for the first time.
    /// </summary>
    /// <param name="context">The context representing the state of the game or environment at the time of entry.</param>
    protected virtual void OnFirstTimeEnterLocation(IContext context)
    {
    }

    /// <summary>
    /// Adds an item of a specified type to the current location's inventory and sets its current location
    /// to this location.
    /// </summary>
    /// <typeparam name="T">
    /// The type of item to add, which must implement the <c>IItem</c> interface and have a parameterless constructor.
    /// </typeparam>
    protected void StartWithItem<T>() where T : IItem, new()
    {
        var item = Repository.GetItem<T>();
        Items.Add(item);
        item.CurrentLocation = this;
    }

    /// <summary>
    ///     This is a wrapper so that child classes have a shorter
    ///     syntax to reference a location in the repository.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    protected T GetLocation<T>() where T : class, ILocation, new()
    {
        return Repository.GetLocation<T>();
    }

    /// <summary>
    ///     Wrapper for base classes
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    protected T GetItem<T>() where T : class, IItem, new()
    {
        return Repository.GetItem<T>();
    }

    /// <summary>
    /// Generates descriptions for all items within the location.
    /// </summary>
    /// <returns>
    /// A string representing the descriptions of all items, including specific details
    /// for items that can be taken and those that cannot. If there are no items, an empty string is returned.
    /// </returns>
    protected virtual string GetItemDescriptions()
    {
        if (Items.Count == 0)
            return string.Empty;

        var result = new StringBuilder();

        // Let's deal with all the "fixed" items like windows and mailboxes. 
        Items.Where(s => s is not ICanBeTakenAndDropped)
            .Aggregate(result, (s, item) => s.AppendLine(item.GenericDescription(this)));

        // Now let's deal with items that can be picked up. 
        Items.Where(s => s is ICanBeTakenAndDropped).Cast<ICanBeTakenAndDropped>()
            .Aggregate(result, (s, item) =>
                s.AppendLine(item.HasEverBeenPickedUp
                    ? item.OnTheGroundDescription(this)
                    : item.NeverPickedUpDescription(this)));

        return Environment.NewLine + result.ToString().Trim();
    }

    // Syntactic sugar 
    protected MovementParameters Go<T>() where T : class, ILocation, new()
    {
        return new MovementParameters { Location = GetLocation<T>() };
    }
}