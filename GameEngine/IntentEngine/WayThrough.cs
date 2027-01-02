using System.Text.RegularExpressions;
using Model.Interface;
using Model.Item;
using Model.Movement;

namespace GameEngine.IntentEngine;

/// <summary>
///     Going somewhere by naming it. "go through the door" is one thing to a player, and the parser answers it in
///     whichever shape it likes that day: a move with the door tagged on, a go-to, a boarding, a leaving, or an action
///     with a verb of going. Each shape's engine asks the map the same question
///     (<see cref="DestinationNavigation" />): which exit does the name pick out, by the place it leads to, a name
///     that exit gives the place, or the door it goes through? This is the reading of the two action shapes, which
///     otherwise know nothing of exits, so the same words work for every door.
///     <para>
///     What counts as going is the original's: WALK, BOARD and THROUGH pass through a door (KITCHEN-WINDOW-F,
///     zork1/1actions.zil:251-256), WALK TO and WALK AROUND do not (zork1/gsyntax.zil:532-539).
///     </para>
/// </summary>
internal static class WayThrough
{
    // Verbs that mean passing through on their own: the original's BOARD and THROUGH.
    private static readonly string[] PassVerbs = ["enter", "board", "through", "exit", "leave"];

    // The original's WALK and its synonyms (zork1/gsyntax.zil:542).
    private static readonly string[] WalkVerbs = ["walk", "go", "run", "proceed", "step"];

    // Verbs that only mean going when the player also said where: "climb through the window" is a way in,
    // "climb the window" is not.
    private static readonly string[] VerbsThatNeedAPreposition =
        ["climb", "crawl", "squeeze", "jump", "leap", "slip", "dive", "get", "move", "head", "travel", "hop"];

    private static readonly string[] Through = ["through", "thru", "via", "with", "by", "using"];
    private static readonly string[] Inward = ["in", "into", "inside"];
    private static readonly string[] Outward = ["out", "out of"];
    private static readonly string[] Towards = ["to", "into", "in", "inside"];

    private const string Prepositions =
        @"out\s+of|away\s+from|through|thru|into|inside|in|via|with|using|out|towards|toward|to|around|at|from|past|over|onto|on|under|behind|by|near";

    /// <summary>
    ///     "go to" the thing the action names, when its words say to go and name one exit of this room; otherwise
    ///     null. Asked once nothing in the room has answered the action itself: the rainbow says what walking on it
    ///     is like, and a boat is boarded.
    /// </summary>
    public static GoToDestinationIntent? GoingThere(SimpleIntent action, IContext context) =>
        MaySayToGo(action) && TheOneExit(action.Noun, context) is { } named && Goes(action, named, context)
            ? GoTo(action.Noun!, action)
            : null;

    /// <summary>"enter the house through the window": both nouns name the same way out of the room.</summary>
    public static GoToDestinationIntent? GoingThere(MultiNounIntent action, IContext context) =>
        IsAVerbOfGoing(action.Verb) &&
        TheOneExit(action.NounOne, context) is { } there &&
        TheOneExit(action.NounTwo, context) is { } through &&
        there.Direction == through.Direction
            ? GoTo(action.NounOne, action)
            : null;

    private static GoToDestinationIntent GoTo(string noun, IntentBase intent) =>
        new() { Destination = noun, Message = intent.Message, Pronouns = intent.Pronouns };

    /// <summary>
    ///     The one exit of this room the name picks out, and whether it names the exit's door. A thing in the room
    ///     that goes by the name answers for itself first, unless it is such a door: "enter sack" is about the sack,
    ///     and the rainbow says what walking on it is like.
    /// </summary>
    private static (Direction Direction, bool ByItsDoor)? TheOneExit(string? noun, IContext context)
    {
        if (Repository.GetItemInScope(noun, context) is { } here &&
            context.CurrentLocation.DirectionGatedBy(here, context) is null)
            return null;

        if (DestinationNavigation.ResolveAllAdjacent(noun, context) is not [var only])
            return null;

        var door = context.CurrentLocation.Navigate(only.Direction, context)?.GatingItem;
        return (only.Direction, door is not null && NounMatch.CouldName(door, noun));
    }

    private static bool MaySayToGo(SimpleIntent action) =>
        Is(PassVerbs, action.Verb) || Is(WalkVerbs, action.Verb) ||
        (Is(VerbsThatNeedAPreposition, action.Verb) && PrepositionOf(action) is not null);

    private static bool IsAVerbOfGoing(string verb) =>
        Is(PassVerbs, verb) || Is(WalkVerbs, verb) || Is(VerbsThatNeedAPreposition, verb);

    /// <summary>
    ///     Does the action say to go that way? Through a door: a verb of passing or walking, with no preposition or
    ///     one of passing through; a verb like "climb" only with one. To a place: the same verbs, towards it.
    /// </summary>
    private static bool Goes(SimpleIntent action, (Direction Direction, bool ByItsDoor) exit, IContext context)
    {
        var preposition = PrepositionOf(action);
        var fits = exit.ByItsDoor
            ? IsPassingThrough(preposition, exit.Direction, context)
            : preposition is not null && (Towards.Contains(preposition) || Through.Contains(preposition));

        if (Is(PassVerbs, action.Verb) || Is(WalkVerbs, action.Verb))
            return preposition is null || fits;

        return Is(VerbsThatNeedAPreposition, action.Verb) && fits;
    }

    /// <summary>
    ///     Through is through from either side. In and into only lead the way the room's own "in" does, and out the
    ///     way its "out" does: "climb out of the window" behind the house is not a way into the house.
    /// </summary>
    private static bool IsPassingThrough(string? preposition, Direction direction, IContext context)
    {
        if (preposition is null)
            return false;
        if (Through.Contains(preposition))
            return true;

        var leadsTo = context.CurrentLocation.Navigate(direction, context)?.Location;
        bool IsTheWay(Direction word) =>
            context.CurrentLocation.Navigate(word, context)?.Location is { } there && ReferenceEquals(there, leadsTo);

        var isTheWayIn = IsTheWay(Direction.In);
        var isTheWayOut = IsTheWay(Direction.Out);
        return (Inward.Contains(preposition) && !isTheWayOut) || (Outward.Contains(preposition) && !isTheWayIn);
    }

    /// <summary>
    ///     The preposition joining the verb to the noun: the parser's tag when it gave one, otherwise read back from
    ///     the player's own words, since the parser is told to leave the tag out when there is only one noun.
    /// </summary>
    private static string? PrepositionOf(SimpleIntent action)
    {
        if (!string.IsNullOrWhiteSpace(action.Adverb))
            return Regex.Replace(action.Adverb.Trim(), @"\s+", " ").ToLowerInvariant();

        var lastWord = (action.Noun ?? string.Empty).Trim().Split(' ').LastOrDefault();
        if (string.IsNullOrEmpty(lastWord))
            return null;

        // The preposition nearest the noun: "go in through the window" is through it.
        var matches = Regex.Matches(action.OriginalInput ?? string.Empty,
            $@"\b({Prepositions})\s+(?=(?:[\w'-]+\s+){{0,3}}{Regex.Escape(lastWord)}\b)", RegexOptions.IgnoreCase);
        return matches.Count == 0
            ? null
            : Regex.Replace(matches[^1].Groups[1].Value, @"\s+", " ").ToLowerInvariant();
    }

    private static bool Is(string[] verbs, string? verb) =>
        verbs.Contains(verb?.Trim() ?? string.Empty, StringComparer.OrdinalIgnoreCase);
}
