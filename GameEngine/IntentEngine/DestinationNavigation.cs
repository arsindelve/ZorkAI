using Model.AIGeneration;
using Model.Intent;
using Model.Interaction;
using Model.Interface;
using Model.Location;
using Model.Movement;

namespace GameEngine.IntentEngine;

/// <summary>
/// Destination-based navigation (issue #268): turns a typed ROOM NAME into a single move, but only
/// when that room is a direct exit of the room the player is standing in. We deliberately do NOT
/// pathfind, walk multiple rooms, or index rooms the player hasn't seen — you can only name a
/// neighbour, which inherently can't leak the map and lets first-time entry (e.g. "enter the kitchen"
/// from Behind House) work.
///
/// Matching is on whole WORDS of the room's name (plus any opt-in synonyms), so the player can use a
/// natural short form — "enter the shuttle" -> "Shuttle Car Betty", "go to the office" -> "Brig
/// Office" — rather than the exact room title. An exit also answers to the door it goes through (its
/// GatingItem's nouns: "go through the window") and to any DestinationAliases it declares for this side
/// ("house" from Behind House). A term that is exactly what was typed beats one that only contains it,
/// as long as that exact match survives the filters below. A name that resolves to two+ neighbours asks
/// "which one?".
/// </summary>
internal static class DestinationNavigation
{
    // Every real direction a Map can define an exit for, derived from the enum so a newly added
    // Direction is probed automatically. We probe each because the only public way to ask "where does
    // this exit lead?" is ILocation.Navigate(direction) — the Map itself is protected.
    private static readonly Direction[] AllDirections =
        Enum.GetValues<Direction>().Where(d => d != Direction.Unknown).ToArray();

    /// <summary>
    /// Resolve a typed room name against the current room's exits and produce the turn result:
    /// a single move (one match), a "which one?" disambiguation (two+ matches), or <c>null</c> when no
    /// adjacent room matches — leaving the caller to decide the context-appropriate refusal. Shared by
    /// both the "go to &lt;room&gt;" and "enter &lt;room&gt;" entry points so the move/disambiguate flow lives in
    /// one place.
    /// </summary>
    public static async Task<(InteractionResult? resultObject, string ResultMessage)?> TryNavigate(
        string? destination, IContext context, IGenerationClient generationClient)
    {
        if (AlreadyInside(destination, context) is { } alreadyThere)
            return (null, alreadyThere);

        var matches = ResolveAllAdjacent(destination, context);

        switch (matches.Count)
        {
            case 0:
                return null;

            case 1:
                // Single hop: reuse the full movement pipeline so a gated exit yields its own message
                // ("The kitchen window is closed.") instead of a teleport, and the leave/enter hooks
                // and turn side-effects all fire normally.
            {
                // When the name was the object gating the exit ("go through the window"), that object
                // becomes "it", as in the original, where IT is the last direct object.
                var gate = context.CurrentLocation.Navigate(matches[0].Direction, context)?.GatingItem;
                var namedTheGate = gate is not null &&
                                   Match(gate.NounsForMatching, Normalize(destination!)) != MatchQuality.None;
                var from = context.CurrentLocation;

                var moved = await new MoveEngine().Process(
                    new MoveIntent { Direction = matches[0].Direction }, context, generationClient);

                if (namedTheGate && !ReferenceEquals(from, context.CurrentLocation))
                    context.LastNoun = Normalize(destination!);

                return moved;
            }

            default:
                // Ambiguous → hand the engine's existing disambiguation flow a prompt. The
                // InteractionMessage must ALSO be the ResultMessage so the player sees the question this
                // turn (mirrors SimpleInteractionEngine's disambiguation return).
                var disambiguation = BuildDisambiguation(matches);
                return (disambiguation, disambiguation.InteractionMessage);
        }
    }

    /// <summary>
    /// Every exit of the CURRENT room whose destination room matches the typed name, deduped by room
    /// (a room reachable two ways counts as one; we keep a currently-passable direction when there is
    /// one so an open route is preferred over a gated one). Empty when nothing matches.
    /// </summary>
    public static IReadOnlyList<(Direction Direction, ILocation Room)> ResolveAllAdjacent(
        string? destination, IContext context)
    {
        if (string.IsNullOrWhiteSpace(destination))
            return [];

        var target = Normalize(destination);

        // Probe each exit exactly once and capture its passability now, so we never re-Navigate (and
        // re-build the room's Map) while deduping/ordering below.
        var matches = new List<(Direction Direction, ILocation Room, bool CanGo, MatchQuality Quality)>();
        foreach (var dir in AllDirections)
        {
            // Navigate() returns the MovementParameters for this exit even when CanGo is currently
            // false (e.g. a closed door), so we can match the room name now and still let MoveEngine
            // surface the gated failure later. Location is null for blocked/message-only exits.
            var movement = context.CurrentLocation.Navigate(dir, context);
            var room = movement?.Location;
            if (room is null)
                continue;

            var quality = Match(Terms(room, movement!), target);
            if (quality != MatchQuality.None)
                matches.Add((dir, room, movement!.CanGo(context), quality));
        }

        // A term that IS what the player typed beats one that merely contains it as a word: from Behind
        // House, "house" names the window exit outright (its DestinationAliases) and is only a word in
        // "North of House" and "South of House", so it means the Kitchen, not "which side of the house?".
        // Applied before the passable preference, so a shut window still answers for itself ("The kitchen
        // window is closed.") rather than handing the turn to a merely open neighbour.
        //
        // But only when an exact match SURVIVES the rest of the choice. From the Clearing, "forest" is
        // exactly two rooms both named "Forest" - indistinguishable, so both are dropped - and a word of
        // "Forest Path". Filtering to the exact matches first threw Forest Path away and then lost the
        // Forests too, refusing a name that used to resolve; so when the exact matches come to nothing,
        // the choice is made over every match, as it was before exact matches were preferred.
        var exact = matches.Where(m => m.Quality == MatchQuality.Exact).ToList();
        if (exact.Count > 0 && exact.Count < matches.Count && Choose(exact) is { Count: > 0 } exactChoice)
            return exactChoice;

        return Choose(matches);
    }

    // Dedupe by room, prefer what is passable now, and drop indistinguishable repeats.
    private static IReadOnlyList<(Direction Direction, ILocation Room)> Choose(
        List<(Direction Direction, ILocation Room, bool CanGo, MatchQuality Quality)> matches)
    {
        var deduped = matches
            .GroupBy(m => m.Room)
            .Select(g => g.OrderByDescending(m => m.CanGo).First())
            .ToList();

        // Prefer rooms we can actually reach right now. Only offer a gated match (a closed door, or an
        // absent shuttle car whose exit is still on the map) when NOTHING currently matching is
        // passable — that lone gated match then lets MoveEngine surface its specific failure ("The
        // kitchen window is closed.") instead of pretending the room isn't there, while a present
        // neighbour is never drowned out by an absent one.
        var passable = deduped.Where(m => m.CanGo).ToList();
        var chosen = passable.Count > 0 ? passable : deduped;

        // Drop indistinguishable repeats: when 2+ matched rooms share the same name (the maze's 15
        // identical "Maze" rooms, the four "Forest" rooms, the two "Cave"s), the player cannot pick one
        // by name and a "the Maze or the Maze?" prompt would be nonsense — these wander-areas must not
        // be navigable by name. A uniquely-named match (e.g. entering the maze from a named entrance)
        // still resolves. This is what keeps destination navigation from making mazes WORSE.
        // Group by the normalized name once (rather than normalizing each name twice — once to count,
        // once to filter); keep only the groups holding a single room.
        return chosen
            .GroupBy(m => Normalize(m.Room.Name))
            .Where(g => g.Count() == 1)
            .SelectMany(g => g)
            .Select(m => (m.Direction, m.Room))
            .ToList();
    }

    /// <summary>
    /// When the player names the larger place the current room is part of (<see cref="ILocation.InsideOf"/>
    /// - "the house" from the Kitchen), they are already there: say so rather than resolving the name
    /// against the neighbours, where it may be a mere word in another room's name ("Behind House").
    /// Null when the destination names no such place.
    /// </summary>
    public static string? AlreadyInside(string? destination, IContext context)
    {
        if (string.IsNullOrWhiteSpace(destination))
            return null;

        var target = Normalize(destination);
        var place = context.CurrentLocation.InsideOf.FirstOrDefault(p => Normalize(p) == target);
        return place is null ? null : $"You're already in the {Normalize(place)}. ";
    }

    /// <summary>
    /// Builds the engine's existing "which one?" disambiguation when a name matches more than one
    /// adjacent room (e.g. "enter the shuttle" when both cars are at the platform, or "enter elevator"
    /// in the Elevator Lobby). Reply keys are each room's DISTINGUISHING words ("betty", "upper") plus
    /// any non-shared synonyms; the replacement re-issues "go to the &lt;full name&gt;" so the follow-up
    /// resolves to exactly one room.
    /// </summary>
    public static DisambiguationInteractionResult BuildDisambiguation(
        IReadOnlyList<(Direction Direction, ILocation Room)> matches)
    {
        var wordsByRoom = matches.Select(m => (m.Room, Words: WordsOf(m.Room))).ToList();

        // A word shared by 2+ matched rooms ("shuttle", "car", "elevator") can't tell them apart, so it
        // must never be a reply key. Counting DISTINCT rooms (WordsOf is already per-room distinct)
        // means a word a single room merely repeats isn't mistaken for shared.
        var shared = wordsByRoom
            .SelectMany(r => r.Words)
            .GroupBy(w => w)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet();

        var responses = new Dictionary<string, string>();
        foreach (var (room, words) in wordsByRoom)
        {
            // Re-issue the FULL, unambiguous room name; "go to the <name>" then resolves to exactly
            // this room.
            var canonical = Normalize(room.Name);

            // Reply keys: the room's distinguishing words, plus any of its synonyms that aren't
            // themselves a shared word, plus its full name. We drop single-character keys ("c"/"d" for
            // "Dorm C"/"Dorm D"): the DisambiguationProcessor matches replies by SUBSTRING, so a lone
            // letter would collide with any reply that incidentally contains it ("the se-c-ond one").
            // The full name always remains a usable, unambiguous answer.
            var keys = words.Where(w => !shared.Contains(w))
                .Concat(Terms(room).Select(Normalize).Where(t => !shared.Contains(t)))
                .Where(k => k.Length > 1)
                .Append(canonical);

            foreach (var key in keys)
                responses[key] = canonical;
        }

        var message = "Which do you mean, " +
                      string.Join(" or ", matches.Select(m => $"the {m.Room.Name}")) + "?";

        return new DisambiguationInteractionResult(message, responses, "go to the {0}");
    }

    // Everything a player may call this room: its display name plus any opt-in synonyms. Overrides of
    // ILocation.NounsForMatching ADD aliases (a colour, "kitchen" for a room titled "Mess Hall"); they
    // never have to repeat the name, since the name's own words already match.
    private static IEnumerable<string> Terms(ILocation room) => room.NounsForMatching.Prepend(room.Name);

    // Everything a player may call the place one particular exit leads to: the room's own terms, plus
    // the door the exit goes through ("go through the window" names the passage the window gates, just
    // as "enter window" does via DoorReroute, issue #262) and any aliases that exit declares for its
    // destination as seen from this side.
    private static IEnumerable<string> Terms(ILocation room, MovementParameters exit) =>
        Terms(room)
            .Concat(exit.GatingItem?.NounsForMatching ?? [])
            .Concat(exit.DestinationAliases);

    private enum MatchQuality
    {
        None,

        // `target` appears as a whole-word phrase within a term: "shuttle" in "Shuttle Car Betty",
        // "office" in "Brig Office".
        Word,

        // `target` is the whole term.
        Exact
    }

    private static MatchQuality Match(IEnumerable<string> terms, string target)
    {
        var quality = MatchQuality.None;
        foreach (var term in terms.Select(Normalize))
        {
            if (term == target)
                return MatchQuality.Exact;

            if ($" {term} ".Contains($" {target} "))
                quality = MatchQuality.Word;
        }

        return quality;
    }

    private static HashSet<string> WordsOf(ILocation room) =>
        Terms(room)
            .SelectMany(t => Normalize(t).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToHashSet();

    private static readonly string[] LeadingArticles = ["the ", "a ", "an "];

    private static string Normalize(string s)
    {
        s = s.Trim().ToLowerInvariant();
        foreach (var article in LeadingArticles)
            if (s.StartsWith(article))
                return s[article.Length..];
        return s;
    }
}
