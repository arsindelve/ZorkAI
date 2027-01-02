using GameEngine.IntentEngine;
using GameEngine.StaticCommand.Implementation;
using Model.AIGeneration;
using Model.AIParsing;
using Model.Intent;
using Model.Interface;
using Model.Item;

namespace GameEngine.Item.ItemProcessor;

/// <summary>
///     Take and drop by way of the GPT list parser: it reads a list of the objects in reach (take) or in hand
///     (drop) and names what the player wants. Used when <see cref="TakeDropSelector" /> is absent or
///     gives no answer. Its answer is acted on as the selector's is; only an empty one is second-guessed.
/// </summary>
internal sealed partial class TakeDropListFallback(IAITakeAndAndDropParser itemParser)
{
    public async Task<InteractionResult?> Drop(IContext context, SimpleIntent action, IGenerationClient client)
    {
        var (items, listed) = await Ask(take: false, context, action);

        // The parser named nothing
        if (items.Names.Length == 0)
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

        return await TakeOrDropInteractionProcessor.DropChosen(context,
            Chosen(items, listed, action.Pronouns, noun => Repository.GetItemInInventory(noun, context) ?? Repository.GetItem(noun)), client);
    }

    public async Task<InteractionResult?> Take(IContext context, SimpleIntent action, IGenerationClient client)
    {
        var (items, listed) = await Ask(take: true, context, action);

        // The parser named nothing
        if (items.Names.Length == 0)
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

        return await TakeOrDropInteractionProcessor.TakeChosen(context,
            Chosen(items, listed, action.Pronouns, noun => Repository.GetItemInScope(noun, context)), client);
    }

    /// <summary>
    /// Asks the list parser which of the objects in reach the command means. It is shown the objects themselves, one
    /// to a line, each by a name of its own, and not the room description or the inventory as the player reads them:
    /// from prose it named fixed scenery ("take everything but the sword" took in the rug and the trophy case), and
    /// it could not know what a pronoun stood for. A name it gives back from the list is that object; any other name
    /// is looked up as the player's own word for something.
    /// </summary>
    private async Task<(TakeDropNames Names, IReadOnlyDictionary<string, IItem> Listed)> Ask(bool take, IContext context,
        SimpleIntent action)
    {
        var command = action.Pronouns?.Command ?? action.OriginalInput;
        var (listing, also) = TakeDropSelector.Listing(take, command, context, action.Pronouns);
        var lines = string.Join(Environment.NewLine, listing.Select(line => line.Line).Append(also)).TrimEnd();

        var names = WithoutArticles(take
            ? await itemParser.GetListOfItemsToTake(command, lines)
            : await itemParser.GetListOfItemsToDrop(command, lines));

        var listed = new Dictionary<string, IItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var (item, name, _) in listing)
            listed.TryAdd(name, item);
        return (names, listed);
    }

    /// <summary>
    /// The parser's answer as a choice of objects, which is then taken or dropped exactly as the selector's is. A
    /// name from the list it was shown is that object. Any other name is the player's own word, given back because
    /// nothing in the list fits it, or another way of naming an object. It stands for an object only when every
    /// word of it is one of that object's own: something in the list, or something here that the list leaves out (a
    /// bedistor fused to its socket can't be taken, and has its own answer for trying). Otherwise the thing is
    /// missing. A lone name that is a noun of several of the listed objects is a question for the player, and so are
    /// several objects named when the parser says the player wants one. A name is never
    /// matched loosely: "lower card", with only the ID card about, used to find the ID card by
    /// its "card" (issues #502 and #536).
    /// </summary>
    private static TakeDropChoice Chosen(TakeDropNames answer, IReadOnlyDictionary<string, IItem> listed,
        PronounMeanings? pronouns, Func<string, IItem?> resolveNoun)
    {
        var names = answer.Names;
        var items = new List<IItem>();
        var missing = new List<string>();
        foreach (var name in names)
        {
            // The pronoun itself for an answer: what it means is already settled.
            if (pronouns?.Objects.TryGetValue(name.ToLowerInvariant(), out var meant) == true && meant.Count > 0)
            {
                items.AddRange(meant.Except(items));
                continue;
            }

            if (!listed.TryGetValue(name, out var item))
            {
                var namedBy = listed.Values.Distinct().Where(candidate => NounMatch.IsInItsOwnWords(candidate, name)).ToList();

                // The one name it gave is the player's word, and is a noun of several of the objects ("lantern",
                // holding the brass one and the burned-out one): which of them is for the player to say. A noun of
                // just one of them is that one: "gold" is the pot of gold, though it is a word of the gold coffin's.
                var itsNoun = namedBy.Where(candidate =>
                    candidate.NounsForMatching.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
                if (itsNoun.Count > 1 && names.Length == 1)
                    return new TakeDropChoice(itsNoun, [], OneObject: true, SomethingUnknown: false);

                item = namedBy.Count == 1 ? namedBy[0] : resolveNoun(name);
                if (item is not null && !NounMatch.IsInItsOwnWords(item, name))
                    item = null;
            }

            if (item is null)
                missing.Add(name);
            else if (!items.Contains(item))
                items.Add(item);
        }

        // One object wanted and several named: the parser gave every object the words fit, and the game asks which.
        return new TakeDropChoice(items, missing, answer.OneObject, SomethingUnknown: false);
    }

    /// <summary>
    /// Issue #626: the list parser reads a listing ("A brown sack", "The glass bottle") and sometimes answers with
    /// those lines as written. No noun lookup matches a name with the article on, so every item came back as "you
    /// aren't carrying that" and nothing was dropped. The article is not part of any item's name: take it off.
    /// </summary>
    private static TakeDropNames WithoutArticles(TakeDropNames answer) =>
        new(answer.Names.Select(name => ArticleRegex().Replace(name.Trim(), string.Empty)), answer.OneObject);

    [System.Text.RegularExpressions.GeneratedRegex(@"^(a|an|the)\s+",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex ArticleRegex();

    /// <summary>
    /// For an empty answer to a command that names one object: the object the player's noun names, accepted only
    /// when the noun *precisely* names it (<see cref="NounMatch.PreciselyNames"/>).
    ///
    /// <para>The resolvers used here (<see cref="Repository.GetItemInScope"/>,
    /// <see cref="Repository.GetItemInInventory"/>) match by loose word-boundary containment and reach
    /// into worn/held containers, so resolving the player's noun unguarded lets a bare candidate noun be
    /// dragged out by any phrase that merely ends in it - "lower card" pulling the ID card up by its
    /// "card" (issue #536). Returns null - which the TakeIt/DropIt callers turn into a
    /// <see cref="NoNounMatchInteractionResult"/> - when the noun is empty, resolves to nothing, or resolves
    /// only by a loose suffix-word coincidence.</para>
    /// </summary>
    private static IItem? StrictlyNamedItem(SimpleIntent action, Func<string, IItem?> resolveNoun)
    {
        if (string.IsNullOrWhiteSpace(action.Noun))
            return null;

        var resolved = resolveNoun(action.Noun);
        return resolved is not null && NounMatch.PreciselyNames(resolved, action.Noun) ? resolved : null;
    }
}
