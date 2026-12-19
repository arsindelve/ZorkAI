using System.Text.RegularExpressions;
using GameEngine.IntentEngine;
using GameEngine.Item;
using Model.AIGeneration;
using Model.Intent;
using Model.Interface;
using Model.Movement;
using ZorkOne.Location;

namespace ZorkOne.Item;

public class KitchenWindow : ItemBase, IOpenAndClose, ICanBeExamined
{
    // Verbs that name passing through the window by themselves: the original's BOARD and THROUGH
    // ("enter window" parses as THROUGH, and "exit window" has always walked through the door it names,
    // issue #262).
    private static readonly string[] PassThroughVerbs = ["enter", "board", "through", "exit"];

    // The original's WALK and its synonyms (zork1/gsyntax.zil:542). WALK OBJECT, WALK IN and WALK WITH
    // pass through (V-WALK / V-THROUGH), but WALK TO is V-WALK-TO and WALK AROUND is V-WALK-AROUND
    // (gsyntax.zil:532-539): approaching or circling the window must not climb through it. So these pass
    // through with no preposition or a passing-through one, and never with any other.
    private static readonly string[] WalkVerbs = ["walk", "go", "run", "proceed", "step"];

    // Verbs that only mean "pass through" when the player also said through/into/out of the window -
    // "climb through the window" is a way in, "climb the window" is not.
    private static readonly string[] PassThroughWithPrepositionVerbs =
        ["climb", "crawl", "squeeze", "jump", "leap", "slip", "dive", "get", "move", "head", "travel", "hop"];

    // Through the window works from either side (THROUGH and its synonyms, gsyntax.zil:20); in/into only
    // from outside and out/out of only from the Kitchen, so "climb out of the window" at Behind House is
    // never a way into the house.
    private static readonly string[] ThroughPrepositions = ["through", "thru", "via", "with"];
    private static readonly string[] InwardPrepositions = ["in", "into", "inside"];
    private static readonly string[] OutwardPrepositions = ["out", "out of"];

    // Every preposition a player might put in front of the window, longest first so "out of" wins over
    // "out". Used only to read the preposition back out of the player's words (see PrepositionOf).
    private static readonly Regex PrepositionBeforeTheWindow = new(
        @"\b(out\s+of|away\s+from|through|thru|into|inside|in|via|with|out|towards|toward|to|around|at|from|past|over|onto|on|under|behind|by|near)\s+(?:the\s+)?(?:(?:kitchen|small)\s+)?window\b",
        RegexOptions.IgnoreCase);

    // ADJECTIVE KITCHEN SMALL (zork1/1dungeon.zil:96): the parser keeps adjectives inside the noun, so the
    // full names must match too, or "climb through the kitchen window" never reaches this item.
    public override string[] NounsForMatching => ["window", "kitchen window", "small window"];

    public string ExaminationDescription => IsOpen
        ? "The kitchen window is open, but I can't tell what's beyond it."
        : !HasEverBeenOpened
            ? "The window is slightly ajar, but not enough to allow entry"
            : "The kitchen window is closed.";

    public bool IsOpen { get; set; }

    public string NowOpen(ILocation currentLocation)
    {
        return "With great effort, you open the window far enough to allow entry.";
    }

    public string NowClosed(ILocation currentLocation)
    {
        return "The window closes (more easily than it opened).";
    }

    public string AlreadyOpen => "Too late for that";

    public string AlreadyClosed => "Too late for that.";

    public bool HasEverBeenOpened { get; set; }

    public string? CannotBeOpenedDescription(IContext context)
    {
        return null;
    }

    /// <summary>
    ///     Going through the window walks through it, and looking through it looks, decided by the parsed
    ///     verb and the preposition (the parser's, or else the player's own; see <see cref="PrepositionOf" />),
    ///     never by matching whole phrases of the raw text. In the original the window itself answers WALK,
    ///     BOARD and THROUGH by walking to the other side, and LOOK-INSIDE by describing what lies beyond
    ///     (KITCHEN-WINDOW-F, zork1/1actions.zil:251-262). The way through is whichever exit of the
    ///     current room the window gates, so the same code walks in from Behind House and out from the
    ///     Kitchen, and a shut window answers with that exit's own "The kitchen window is closed."
    /// </summary>
    public override async Task<InteractionResult?> RespondToSimpleInteraction(SimpleIntent action, IContext context,
        IGenerationClient client, IItemProcessorFactory itemProcessorFactory)
    {
        if (action.MatchNounAndAdjective(NounsForMatching))
        {
            var inTheKitchen = context.CurrentLocation is Kitchen;
            var preposition = PrepositionOf(action);

            if (action.MatchVerb(Verbs.LookVerbs) && (IsPassingThrough(preposition, true) ||
                                                      IsPassingThrough(preposition, false)))
                return new PositiveInteractionResult(inTheKitchen
                    ? "You can see a clear area leading towards a forest. "
                    : "You can see what appears to be a kitchen. ");

            var goesThrough =
                (action.MatchVerb(PassThroughVerbs) || action.MatchVerb(WalkVerbs)
                    ? preposition is null || IsPassingThrough(preposition, inTheKitchen)
                    : action.MatchVerb(PassThroughWithPrepositionVerbs) && IsPassingThrough(preposition, inTheKitchen));

            if (goesThrough && context.CurrentLocation.DirectionGatedBy(this, context) is { } direction)
            {
                var (resultObject, resultMessage) = await new MoveEngine().Process(
                    new MoveIntent { Direction = direction }, context, client);
                return resultObject ?? new PositiveInteractionResult(resultMessage);
            }
        }

        return await base.RespondToSimpleInteraction(action, context, client, itemProcessorFactory);
    }

    /// <summary>
    ///     The preposition joining the verb to the window: the parser's tag when it gave one, otherwise read
    ///     back from the player's own words. The parser's prompt tells the model to omit
    ///     &lt;preposition&gt; when there is only one noun (ParsingHelper, rule 4), so for "climb through
    ///     the window" the preposition is usually only in the input - the same trap as
    ///     RainbowInteraction.IsAdverbOrOriginalInput.
    /// </summary>
    private static string? PrepositionOf(SimpleIntent action)
    {
        if (!string.IsNullOrWhiteSpace(action.Adverb))
            return Regex.Replace(action.Adverb.Trim(), @"\s+", " ").ToLowerInvariant();

        var match = PrepositionBeforeTheWindow.Match(action.OriginalInput ?? string.Empty);
        return match.Success ? Regex.Replace(match.Groups[1].Value, @"\s+", " ").ToLowerInvariant() : null;
    }

    private static bool IsPassingThrough(string? preposition, bool fromTheKitchen) =>
        preposition is not null &&
        (ThroughPrepositions.Contains(preposition) ||
         (fromTheKitchen ? OutwardPrepositions : InwardPrepositions).Contains(preposition));
}
