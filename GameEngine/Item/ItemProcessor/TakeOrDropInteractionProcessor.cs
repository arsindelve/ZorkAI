using GameEngine.IntentEngine;
using GameEngine.StaticCommand.Implementation;
using Model;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.AIParsing;
using Model.Interface;
using Model.Item;
using Model.Location;

namespace GameEngine.Item.ItemProcessor;

/// <summary>
/// The TakeOrDropInteractionProcessor class is responsible for managing interactions
/// related to taking or dropping items within the game. It implements the IVerbProcessor
/// interface to process specific user actions.
/// This class provides functionality to handle the logic for dropping an item from the context,
/// considering various conditions such as whether the item is worn or if it requires special
/// handling based on the current location.
/// </summary>
public class TakeOrDropInteractionProcessor : IVerbProcessor
{
    /// <summary>Used when the selector is absent or has no answer: the GPT list parser and its guards.</summary>
    private readonly TakeDropListFallback _listFallback;
    private readonly TakeDropSelector? _selector;

    /// <summary>
    /// Processes interactions related to taking or dropping items in a gaming context.
    /// </summary>
    /// <param name="itemParser">The GPT list parser: reads the room or inventory description.</param>
    /// <param name="selector">
    /// Asked first when given: picks from the objects actually in reach. When it gives no answer the GPT
    /// list parser is used instead, exactly as before.
    /// </param>
    public TakeOrDropInteractionProcessor(IAITakeAndAndDropParser itemParser, TakeDropSelector? selector = null)
    {
        _listFallback = new TakeDropListFallback(itemParser);
        _selector = selector;
    }

    /// <summary>
    /// Processes interaction verbs, such as taking or dropping an item, based on the provided context and parameters.
    /// </summary>
    /// <param name="action">The action that contains the interaction verb to be processed.</param>
    /// <param name="context">The context in which the interaction takes place, including information about the current state of the game or system.</param>
    /// <param name="item">The target item that the action is being performed on.</param>
    /// <param name="client">The generation client used for any additional logic or AI-driven interactions required during processing.</param>
    /// <returns>An <see cref="InteractionResult"/> indicating the outcome of the interaction, or null if no valid action was processed.</returns>
    /// <exception cref="Exception">Thrown when the item does not implement required interfaces for the action.</exception>
    async Task<InteractionResult?> IVerbProcessor.Process(SimpleIntent action, IContext context,
        IInteractionTarget item,
        IGenerationClient client)
    {
        if (item is not ICanBeTakenAndDropped)
            throw new Exception();

        var verb = action.Verb.ToLowerInvariant().Trim();

        if (Verbs.TakeVerbs.Contains(verb))
            return await GetItemsToTake(context, action, client);

        if (Verbs.DropVerbs.Contains(verb))
            return await GetItemsToDrop(context, action, client);

        return null;
    }

    /// <summary>
    /// Processes a take interaction within the defined context.
    /// </summary>
    /// <param name="action">The take intent containing details of the interaction.</param>
    /// <param name="context">The context in which the take operation occurs.</param>
    /// <param name="client"></param>
    /// <returns>A tuple containing the interaction result and an associated message.</returns>
    public async Task<(InteractionResult? resultObject, string? ResultMessage)> Process(TakeIntent action,
        IContext context, IGenerationClient client)
    {
        var takeAction = new SimpleIntent
        {
            OriginalInput = action.OriginalInput, Verb = "take", Noun = action.Noun, Pronouns = action.Pronouns
        };

        var result = await GetItemsToTake(context, takeAction, client);

        if (result is null or NoNounMatchInteractionResult)
        {
            // Issue #577: the noun resolved to no real item, but it may still name the room's (or the
            // game's) inert scenery, whose authored "you can't take that" this path never consulted -
            // so every CannotBeTakenReason in every game was reachable only by phrasing luck. Which
            // intent shape the live parser produces varies by noun, and the canonical verb is the one
            // that landed here: "get wall" answered, "take wall" got improvised prose that contradicted
            // the game's own facts. Asked AFTER the item lookup, exactly as LocationBase orders it, so a
            // genuine object sharing the noun still wins. Nothing is scenery in the dark - the
            // SimpleIntent path never reaches its own scenery branch without light (SimpleInteractionEngine),
            // and TakeIt's darkness guard (issue #342) is skipped entirely when no item resolved.
            if (context.CurrentLocation?.MatchScenery(takeAction, context) is { } scenery)
            {
                var refusal = context.ItIsDarkHere ? TooDark : scenery.TakeRefusal;
                return (new PositiveInteractionResult(refusal), refusal);
            }

            var message = await client.GenerateNarration(
                new TakeSomethingThatIsNotPortable(action.OriginalInput), context.SystemPromptAddendum);
            return (new PositiveInteractionResult(message), message);
        }

        return (result, result.InteractionMessage);
    }

    public async Task<(InteractionResult? resultObject, string? ResultMessage)> Process(DropIntent action,
        IContext context, IGenerationClient client)
    {
        var result = await GetItemsToDrop(context,
            new SimpleIntent
            {
                OriginalInput = action.OriginalInput, Verb = "drop", Noun = action.Noun, Pronouns = action.Pronouns
            }, client);

        if (result is null or NoNounMatchInteractionResult)
        {
            var message = await client.GenerateNarration(
                new DropSomethingTheyDoNotHave(action.OriginalInput), context.SystemPromptAddendum);
            return (new PositiveInteractionResult(message), message);
        }

        return (result, result.InteractionMessage);
    }

    private const string TooDark = "It's too dark to see! ";
    private const string DoNotHaveThat = "You don't have that!";

    /// <summary>
    /// Takes exactly what the selector chose. These are the objects themselves, each judged on its own against the
    /// whole command, so none of the second-guessing the list parser's names need applies.
    /// </summary>
    internal static async Task<InteractionResult> TakeChosen(IContext context, TakeDropChoice choice,
        IGenerationClient client) => choice switch
    {
        { OneObject: true, Items.Count: > 1 } => NounDisambiguator.Between(choice.Items, "take {0}"),
        { Items: [var only], Missing: [] } => TakeIt(context, only),
        { Items: [] } when context.ItIsDarkHere => new PositiveInteractionResult(TooDark),
        { Items: [], Missing.Count: <= 1 } => new NoNounMatchInteractionResult(),
        _ => new PositiveInteractionResult(await TakeEverythingProcessor.TakeAll(context, WithNames(choice), client))
    };

    /// <summary>Drops exactly what the selector chose; see <see cref="TakeChosen"/>.</summary>
    internal static async Task<InteractionResult> DropChosen(IContext context, TakeDropChoice choice,
        IGenerationClient client) => choice switch
    {
        { OneObject: true, Items.Count: > 1 } => NounDisambiguator.Between(choice.Items, "drop {0}"),
        { Items: [var only], Missing: [] } => DropIt(context, only),
        { Items: [], Missing: [] } => new NoNounMatchInteractionResult(),
        { Items: [], Missing: [_] } => new PositiveInteractionResult(DoNotHaveThat),
        _ => new PositiveInteractionResult(await DropEverythingProcessor.DropAll(context, WithNames(choice), client))
    };

    /// <summary>
    /// "take the bottle and the spaceship": the bottle has its answer, and the spaceship, which no object or name in the
    /// game matches, gets the narrator's. When nothing it asks for can be acted on, the answer to the whole
    /// command ("It's too dark to see!") covers the spaceship too.
    /// </summary>
    private static async Task<InteractionResult> WithAnswerForTheUnknown(InteractionResult result, TakeDropChoice choice,
        string command, IContext context, IGenerationClient client)
    {
        if (!choice.SomethingUnknown || choice.Items.Count == 0 || result is not PositiveInteractionResult)
            return result;

        var dealtWith = WithNames(choice).Select(thing => thing.noun).ToList();
        var message = await client.GenerateNarration(new AskedForSomethingUnknown(command, dealtWith),
            context.SystemPromptAddendum);
        return new PositiveInteractionResult($"{result.InteractionMessage.Trim()}{Environment.NewLine}{message}");
    }

    private static List<(string noun, IItem? item)> WithNames(TakeDropChoice choice) =>
        choice.Items.Select(item => (item.Name, (IItem?)item))
            .Concat(choice.Missing.Select(name => (name, (IItem?)null)))
            .ToList();

    private async Task<InteractionResult?> GetItemsToDrop(IContext context, SimpleIntent action, IGenerationClient client)
    {
        if (string.IsNullOrEmpty(action.OriginalInput))
            return null;

        if (_selector is not null && await _selector.SelectToDrop(action.OriginalInput, context, action.Pronouns) is { } choice)
            return await WithAnswerForTheUnknown(await DropChosen(context, choice, client), choice, action.OriginalInput,
                context, client);

        return await _listFallback.Drop(context, action, client);
    }

    private async Task<InteractionResult?> GetItemsToTake(IContext context, SimpleIntent action, IGenerationClient client)
    {
        if (string.IsNullOrEmpty(action.OriginalInput))
            return null;

        if (_selector is not null && await _selector.SelectToTake(action.OriginalInput, context, action.Pronouns) is { } choice)
            return await WithAnswerForTheUnknown(await TakeChosen(context, choice, client), choice, action.OriginalInput,
                context, client);

        return await _listFallback.Take(context, action, client);
    }

    public static InteractionResult DropIt(IContext context, IItem? castItem)
    {
        if (castItem is null) return new NoNounMatchInteractionResult();

        // Deliberately flat, unlike Repository.IsItemPossessedBy used by GIVE/SHOW: DROP only ever
        // acts on a top-level held item, even when the resolver above found it nested inside an open
        // container. Proven by WalkthroughTestTwo's "put leaflet in sack" then "drop leaflet" step,
        // which expects "You don't have that!" - the original game requires taking a nested item out
        // before it can be dropped, unlike the (HAVE)-flag reach GIVE/SHOW get into worn containers.
        if (!context.Items.Contains(castItem))
            return new PositiveInteractionResult(DoNotHaveThat);

        if (castItem is IAmClothing { BeingWorn: true })
            return new PositiveInteractionResult("You'll have to take it off, first. ");

        // "it" is the last object handled, also in "drop rope and knife" (issue #341). Remembered by a noun that
        // says which object it was: after "take old battery", "take fresh battery", plain "battery" is either.
        context.LastNoun = OwnName.NounFor(castItem);

        if (context.CurrentLocation is IDropSpecialLocation specialLocation)
            return specialLocation.DropSpecial(castItem, context);

        context.Drop(castItem);
        return new PositiveInteractionResult("Dropped");
    }

    public static InteractionResult TakeIt(IContext context, IItem? castItem)
    {
        if (castItem is null)
            return new NoNounMatchInteractionResult();

        // Issue #342: TakeIntent (a live AI "take" tag) is dispatched here directly from GameEngine,
        // bypassing the darkness guard that SimpleIntent goes through in SimpleInteractionEngine. Mirror
        // the original parser, which only resolves room-visible objects when lit - an item already in
        // inventory stays takeable (falls through to the "already have that" case below) since the player
        // can always feel what they're carrying regardless of light.
        if (context.ItIsDarkHere && !context.Items.Contains(castItem))
            return new PositiveInteractionResult(TooDark);

        if (!string.IsNullOrEmpty(castItem.CannotBeTakenDescription))
        {
            ((ItemBase)castItem).OnFailingToBeTaken(context);
            return new PositiveInteractionResult(castItem.CannotBeTakenDescription);
        }

        if (context.Items.Contains(castItem))
            return new PositiveInteractionResult("You already have that!");

        var container = castItem.CurrentLocation;

        if (container is IOpenAndClose { IsOpen: false })
            return new PositiveInteractionResult("You can't reach something that's inside a closed container.");

        if (!context.HaveRoomForItem(castItem))
            return new PositiveInteractionResult("Your load is too heavy. ");

        // This happens if you try to take something that is a legit object in the room,
        // but it has not been marked with this interface because it cannot be taken. Think doors and engravings.
        // Check this *before* mutating inventory - otherwise a failed take (issue #345) still leaves
        // the item sitting in context.Items even though the player-facing response is a no-op.
        if (castItem is not ICanBeTakenAndDropped takeItem)
            return new NoNounMatchInteractionResult();

        context.Take(castItem);
        context.LastNoun = OwnName.NounFor(castItem);

        var onTakenText = takeItem.OnBeingTaken(context, container);
        container?.OnItemRemovedFromHere(castItem, context);

        return new PositiveInteractionResult(
            $"{(!string.IsNullOrEmpty(onTakenText) ? onTakenText + Environment.NewLine : "Taken. " )} ");
    }
}