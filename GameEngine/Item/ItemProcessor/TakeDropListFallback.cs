using GameEngine.IntentEngine;
using GameEngine.StaticCommand.Implementation;
using Model.AIGeneration;
using Model.AIParsing;
using Model.Interface;
using Model.Item;

namespace GameEngine.Item.ItemProcessor;

/// <summary>
///     Take and drop by way of the GPT list parser: it reads the room description (take) or the inventory
///     listing (drop) and names what the player wants. Used when <see cref="TakeDropSelector" /> is absent or
///     gives no answer. Most of what is here guards against the list parser naming something the player did not.
/// </summary>
internal sealed partial class TakeDropListFallback(IAITakeAndAndDropParser itemParser)
{
    public async Task<InteractionResult?> Drop(IContext context, SimpleIntent action, IGenerationClient client)
    {
        var items = WithoutArticles(await itemParser.GetListOfItemsToDrop(action.OriginalInput,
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
                return TakeOrDropInteractionProcessor.DropIt(context, StrictlyNamedItem(action,
                    noun => Repository.GetItemInInventory(noun, context) ?? Repository.GetItem(noun)));

            var specificItem = Repository.GetItemInInventory(action.Noun, context) ?? Repository.GetItem(action.Noun);
            return specificItem is not null ? TakeOrDropInteractionProcessor.DropIt(context, specificItem) : new NoNounMatchInteractionResult();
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

            return TakeOrDropInteractionProcessor.DropIt(context, item);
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
            return TakeOrDropInteractionProcessor.DropIt(context, StrictlyNamedItem(action,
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

    public async Task<InteractionResult?> Take(IContext context, SimpleIntent action, IGenerationClient client)
    {
        var items = WithoutArticles(await itemParser.GetListOfItemsToTake(action.OriginalInput,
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
                return TakeOrDropInteractionProcessor.TakeIt(context, StrictlyNamedItem(action, noun => Repository.GetItemInScope(noun, context)));

            var specificItem = Repository.GetItemInScope(action.Noun, context);
            return specificItem is not null ? TakeOrDropInteractionProcessor.TakeIt(context, specificItem) : new NoNounMatchInteractionResult();
        }

        if (items.Length == 1)
        {
            // The AI may return a compound phrase (e.g. "brass lantern") that doesn't resolve;
            // fall back to the noun the IntentParser already extracted from the player's input.
            var item = Repository.GetItemInScope(items[0], context)
                       ?? Repository.GetItemInScope(action.Noun, context);

            item = ItemThePlayerActuallyNamed(item, action,
                noun => Repository.GetItemInScope(noun, context));

            return TakeOrDropInteractionProcessor.TakeIt(context, item);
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
            return TakeOrDropInteractionProcessor.TakeIt(context, StrictlyNamedItem(action, noun => Repository.GetItemInScope(noun, context)));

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
}
