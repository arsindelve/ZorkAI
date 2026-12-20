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
public partial class TakeOrDropInteractionProcessor : IVerbProcessor
{
    private readonly IAITakeAndAndDropParser _itemParser;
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
        _itemParser = itemParser;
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
    private static async Task<InteractionResult> TakeChosen(IContext context, TakeDropChoice choice,
        IGenerationClient client) => choice switch
    {
        { OneObject: true, Items.Count: > 1 } => NounDisambiguator.Between(choice.Items, "take {0}"),
        { Items: [var only], Missing: [] } => TakeIt(context, only),
        { Items: [] } when context.ItIsDarkHere => new PositiveInteractionResult(TooDark),
        { Items: [], Missing.Count: <= 1 } => new NoNounMatchInteractionResult(),
        _ => new PositiveInteractionResult(await TakeEverythingProcessor.TakeAll(context, WithNames(choice), client))
    };

    /// <summary>Drops exactly what the selector chose; see <see cref="TakeChosen"/>.</summary>
    private static async Task<InteractionResult> DropChosen(IContext context, TakeDropChoice choice,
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

        var items = WithoutArticles(await _itemParser.GetListOfItemsToDrop(action.OriginalInput,
            context.ItemListDescription(string.Empty + Environment.NewLine, null)));

        // The parser did not see anything in the inventory that seemed like what we asked for
        if (!items.Any())
        {
            // There is still a chance there is something for us to drop. This can happen when the parser is not
            // smart enough to match the noun to the item description. An example of this is the "magnet" which is
            // (deliberately, as a puzzle) described as "a metal bar, curved into a U-shape" which the parser does not
            // understand is a magnet. So as a final attempt, let's see if there is a direct noun match.
            // Issue #362: prefer the scoped inventory match (GetItemInInventory) over the global, unscoped
            // Repository.GetItem(noun) - the latter can resolve to a same-named item elsewhere in the game
            // (e.g. a second Fromitz board) instead of the one actually held. Only fall back to the global
            // lookup when nothing in inventory matches, purely so DropIt can still produce its "you don't
            // have that" message for a real-but-unheld item instead of a silent no-match.
            //
            // Issue #536: for a single-object command, resolve the player's noun strictly - a loose
            // suffix-word match ("drop lower card" -> a top-level-held ID card via its bare "card") must
            // not drop an item the player never named (DropIt's flat guard only shields nested items).
            // Quantified commands keep the old loose lookup.
            if (NounMatch.NamesASingleObject(action.Noun, action.OriginalInput))
                return DropIt(context, StrictlyNamedItem(action,
                    noun => Repository.GetItemInInventory(noun, context) ?? Repository.GetItem(noun)));

            var specificItem = Repository.GetItemInInventory(action.Noun, context) ?? Repository.GetItem(action.Noun);
            return specificItem is not null ? DropIt(context, specificItem) : new NoNounMatchInteractionResult();
        }

        if (items.Length == 1)
        {
            // The AI may return a compound phrase (e.g. "brass lantern") that doesn't resolve;
            // fall back to the noun the IntentParser already extracted from the player's input.
            var item = Repository.GetItemInInventory(items[0], context)
                       ?? Repository.GetItemInInventory(action.Noun, context)
                       ?? Repository.GetItem(items[0])
                       ?? Repository.GetItem(action.Noun);

            item = ItemThePlayerActuallyNamed(item, action,
                noun => Repository.GetItemInInventory(noun, context) ?? Repository.GetItem(noun));

            return DropIt(context, item);
        }

        // Issue #537 (drop side): identical shape to the take branch - the drop list-parser sees the inventory
        // listing and returns everything held when the player names one item the listing doesn't surface
        // directly (e.g. a single item nested in an open held container). A multi-element result for a command
        // that names exactly one object is a non-answer, so resolve the player's own noun and drop that. Only a
        // genuinely quantified command should drop the batch.
        //
        // Issue #536, one branch over: GetItemInInventory also matches by loose containment, and DropIt's flat
        // guard only protects nested items - a top-level-held item ("drop lower card" -> the ID card) would be
        // dropped by its bare noun. StrictlyNamedItem requires a precise name before dropping the resolved object.
        if (NounMatch.NamesASingleObject(action.Noun, action.OriginalInput))
            return DropIt(context, StrictlyNamedItem(action,
                noun => Repository.GetItemInInventory(noun, context) ?? Repository.GetItem(noun)));

        // When dropping multiple items, we need to provide feedback for items that don't exist.
        // Issue #362: same scoped-first fallback as the single-item branch above - an unscoped
        // Repository.GetItem(noun) here could resolve "board" to a same-named instance the player
        // isn't holding, even in a compound "drop board and X" command.
        var itemsWithFeedback = items
            .Select(itemNoun => (itemNoun, Repository.GetItemInInventory(itemNoun, context) ?? Repository.GetItem(itemNoun)))
            .ToList();

        return new PositiveInteractionResult(await DropEverythingProcessor.DropAll(context, itemsWithFeedback, client));
    }

    private async Task<InteractionResult?> GetItemsToTake(IContext context, SimpleIntent action, IGenerationClient client)
    {
        if (string.IsNullOrEmpty(action.OriginalInput))
            return null;

        if (_selector is not null && await _selector.SelectToTake(action.OriginalInput, context, action.Pronouns) is { } choice)
            return await WithAnswerForTheUnknown(await TakeChosen(context, choice, client), choice, action.OriginalInput,
                context, client);

        var items = WithoutArticles(await _itemParser.GetListOfItemsToTake(action.OriginalInput,
            context.CurrentLocation!.GetDescriptionForGeneration(context)));

        // The parser did not see anything in the room description that seemed like what we asked for
        if (!items.Any())
        {
            // There is still a chance there is something for us to pick up. This can happen when the parser is not
            // smart enough to match the noun to the item description. An example of this is the "magnet" which is
            // (deliberately, as a puzzle) described as "a metal bar, curved into a U-shape" which the parser does not
            // understand is a magnet. So as a final attempt, let's see if there is a direct noun match.
            //
            // Issue #536: GetItemInScope matches by loose word-boundary containment and reaches into worn/held
            // containers, so a bare noun ("card" on the ID card) gets dragged out by any "<adjective> card"
            // phrase - "take lower card" in an empty Kitchen quietly pulled the ID card from the uniform pocket
            // and answered a bare "Taken.". This is the same silent wrong-item substitution #502 removed from the
            // single-candidate branch, one branch over. For a single-object command resolve the player's noun
            // strictly: only take what that noun *precisely* names, so a suffix-word coincidence falls through to
            // the standard "that isn't here" refusal. The magnet still works ("magnet" is one of its own nouns).
            // A quantified command never resolves one specific object here, so it keeps the old loose lookup.
            if (NounMatch.NamesASingleObject(action.Noun, action.OriginalInput))
                return TakeIt(context, StrictlyNamedItem(action, noun => Repository.GetItemInScope(noun, context)));

            var specificItem = Repository.GetItemInScope(action.Noun, context);
            return specificItem is not null ? TakeIt(context, specificItem) : new NoNounMatchInteractionResult();
        }

        if (items.Length == 1)
        {
            // The AI may return a compound phrase (e.g. "brass lantern") that doesn't resolve;
            // fall back to the noun the IntentParser already extracted from the player's input.
            var item = Repository.GetItemInScope(items[0], context)
                       ?? Repository.GetItemInScope(action.Noun, context);

            item = ItemThePlayerActuallyNamed(item, action,
                noun => Repository.GetItemInScope(noun, context));

            return TakeIt(context, item);
        }

        // Issue #537: the take list-parser only ever sees the room description and, asked which of *those*
        // things the player wants, returns the whole room when the player names something that isn't in it
        // (the reported case was "take medicine" with the medicine inside a held, open bottle). A multi-element
        // result for a command that names exactly one object is the parser failing to find the noun, not the
        // player asking for all of them - so resolve the player's own noun and take that one thing. Only a
        // genuinely quantified command ("take all", "take X and Y") should sweep the room, and
        // NamesASingleObject is precisely what tells the two apart (issue #502).
        //
        // Issue #536, one branch over: GetItemInScope matches by loose containment and reaches into worn/held
        // containers, so following the noun unguarded would still drag a pocketed item up by a bare noun -
        // "take lower card" in a populated room pulling the ID card out by its "card". StrictlyNamedItem requires
        // the resolved object to be *precisely* named; a suffix-word coincidence falls through to the refusal.
        if (NounMatch.NamesASingleObject(action.Noun, action.OriginalInput))
            return TakeIt(context, StrictlyNamedItem(action, noun => Repository.GetItemInScope(noun, context)));

        // When taking multiple items, we need to provide feedback for items that don't exist
        var itemsWithFeedback = items
            .Select(itemNoun => (itemNoun, Repository.GetItemInScope(itemNoun, context)))
            .ToList();

        return new PositiveInteractionResult(await TakeEverythingProcessor.TakeAll(context, itemsWithFeedback, client));
    }

    /// <summary>
    /// Issue #626: the list parser reads a listing ("A brown sack", "The glass bottle") and sometimes answers with
    /// those lines as written. No noun lookup matches a name with the article on, so every item came back as "you
    /// aren't carrying that" and nothing was dropped. The article is not part of any item's name: take it off.
    /// </summary>
    private static string[] WithoutArticles(string[] names) =>
        names.Select(name => ArticleRegex().Replace(name.Trim(), string.Empty)).ToArray();

    [System.Text.RegularExpressions.GeneratedRegex(@"^(a|an|the)\s+",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex ArticleRegex();

    /// <summary>
    /// Issue #502: the AI take/drop list-parser only ever sees the room description (take) or the
    /// inventory listing (drop), and is asked which of *those* things the player wants. When exactly
    /// one candidate is present it returns that candidate for essentially any noun - a typo, a word
    /// the port doesn't implement, or the name of something the player is carrying - because there is
    /// nothing else it could name. Treating "the parser returned one thing" as "the player asked for
    /// that thing" silently pocketed (or dropped) an unnamed object and answered a bare "Taken."
    ///
    /// <para>This is the take/drop policy: the parser's candidate wins unless the noun the player
    /// actually typed contradicts it, in which case their own noun wins - resolved through
    /// <see cref="StrictlyNamedItem"/> so a loose suffix-word coincidence cannot substitute a different
    /// object (issue #536), and when it resolves to nothing the caller's null handling produces a
    /// <see cref="NoNounMatchInteractionResult"/> instead of a wrong-item success. The predicates it
    /// leans on are general noun logic and live in <see cref="NounMatch"/>; see
    /// <see cref="NounMatch.NamesASingleObject"/> in particular for why a quantified or multi-object
    /// command must be left alone entirely.</para>
    /// </summary>
    private static IItem? ItemThePlayerActuallyNamed(IItem? candidate, SimpleIntent action,
        Func<string, IItem?> resolveNoun)
    {
        // No noun to check against (e.g. a bare "take"/"drop" the parser expanded for us), or nothing
        // resolved at all - leave the caller's existing behavior exactly as it was.
        if (candidate is null || string.IsNullOrWhiteSpace(action.Noun))
            return candidate;

        if (!NounMatch.NamesASingleObject(action.Noun, action.OriginalInput))
            return candidate;

        return NounMatch.CouldName(candidate, action.Noun) ? candidate : StrictlyNamedItem(action, resolveNoun);
    }

    /// <summary>
    /// The single seam through which every take/drop branch resolves the noun the player *actually
    /// typed* as the authoritative pick (the zero-, single- re-resolution, and multi-candidate paths).
    /// It resolves through the given lookup but accepts the result only when the noun *precisely* names
    /// it (<see cref="NounMatch.PreciselyNames"/>).
    ///
    /// <para>The resolvers used here (<see cref="Repository.GetItemInScope"/>,
    /// <see cref="Repository.GetItemInInventory"/>) match by loose word-boundary containment and reach
    /// into worn/held containers, so resolving the player's noun unguarded lets a bare candidate noun be
    /// dragged out by any phrase that merely ends in it - "lower card" pulling the ID card up by its
    /// "card" (issue #536). Funnelling all three branches through here means the precise-name guard
    /// cannot be added to one branch and forgotten in another. Returns null - which the TakeIt/DropIt
    /// callers turn into a <see cref="NoNounMatchInteractionResult"/> - when the noun is empty, resolves
    /// to nothing, or resolves only by a loose suffix-word coincidence.</para>
    /// </summary>
    private static IItem? StrictlyNamedItem(SimpleIntent action, Func<string, IItem?> resolveNoun)
    {
        if (string.IsNullOrWhiteSpace(action.Noun))
            return null;

        var resolved = resolveNoun(action.Noun);
        return resolved is not null && NounMatch.PreciselyNames(resolved, action.Noun) ? resolved : null;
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

        if (context.CurrentLocation is IDropSpecialLocation specialLocation)
            return specialLocation.DropSpecial(castItem, context);

        context.Drop(castItem);
        // Record this item as part of the "them" antecedent so a following "drop/take them" spans
        // a contiguous run of individual takes/drops (issue #248).
        context.RememberAntecedentNoun(castItem.NounsForMatching.FirstOrDefault(), "drop");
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
        context.RememberAntecedentNoun(castItem.NounsForMatching.FirstOrDefault(), "take");

        var onTakenText = takeItem.OnBeingTaken(context, container);
        container?.OnItemRemovedFromHere(castItem, context);

        return new PositiveInteractionResult(
            $"{(!string.IsNullOrEmpty(onTakenText) ? onTakenText + Environment.NewLine : "Taken. " )} ");
    }
}