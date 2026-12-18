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
    // ("enter window" parses as THROUGH), plus its WALK verb and WALK's synonyms (go, run, proceed, step).
    private static readonly string[] PassThroughVerbs =
        ["enter", "board", "through", "walk", "go", "run", "proceed", "step"];

    // Verbs that only mean "pass through" when the player also said through/into the window - "climb
    // through the window" is a way in, "climb the window" is not.
    private static readonly string[] PassThroughWithPrepositionVerbs =
        ["climb", "crawl", "squeeze", "jump", "leap", "slip", "dive", "get", "move", "head", "travel", "hop"];

    private static readonly string[] PassThroughPrepositions = ["through", "thru", "in", "into", "via"];

    private static readonly string[] LookThroughPrepositions = ["through", "thru", "in", "into", "inside"];

    public override string[] NounsForMatching => ["window"];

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
    ///     verb and preposition rather than the raw text. In the original the window itself answers WALK,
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
            if (action.MatchVerb(Verbs.LookVerbs) && MatchesAny(action.Adverb, LookThroughPrepositions))
                return new PositiveInteractionResult(context.CurrentLocation is Kitchen
                    ? "You can see a clear area leading towards a forest. "
                    : "You can see what appears to be a kitchen. ");

            var goesThrough = action.MatchVerb(PassThroughVerbs) ||
                              (action.MatchVerb(PassThroughWithPrepositionVerbs) &&
                               MatchesAny(action.Adverb, PassThroughPrepositions));

            if (goesThrough && context.CurrentLocation.DirectionGatedBy(this, context) is { } direction)
            {
                var (resultObject, resultMessage) = await new MoveEngine().Process(
                    new MoveIntent { Direction = direction }, context, client);
                return resultObject ?? new PositiveInteractionResult(resultMessage);
            }
        }

        return await base.RespondToSimpleInteraction(action, context, client, itemProcessorFactory);
    }

    private static bool MatchesAny(string? word, string[] candidates) =>
        word is not null && candidates.Any(c => c.Equals(word.Trim(), StringComparison.OrdinalIgnoreCase));
}
