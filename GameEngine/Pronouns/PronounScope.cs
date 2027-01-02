using System.Text.RegularExpressions;
using GameEngine.Location;
using Model.Interface;
using Model.Item;

namespace GameEngine.Pronouns;

/// <summary>
///     Builds what the pronoun resolver is told about one command from the live game: the objects the player can
///     reach (carried, in the room, in open containers), the room's scenery and the last noun the player used, each
///     described the way the pronoun corpus describes its candidates.
/// </summary>
public static partial class PronounScope
{
    [GeneratedRegex("(?<=[a-z0-9])([A-Z])")]
    private static partial Regex WordBoundary();

    public static PronounQuery Build(string command, IContext context)
    {
        var candidates = new List<PronounCandidate>();
        var ids = new HashSet<string>();

        var items = new List<IItem>(context.GetAllItemsRecursively ?? []);
        var lit = !context.ItIsDarkHere;
        if (lit && context.CurrentLocation is ICanContainItems room)
            items.AddRange(room.GetAllItemsRecursively ?? []);

        foreach (var item in items.Distinct())
        {
            var nouns = item.NounsForMatching.Select(n => n.ToLowerInvariant()).Distinct().ToList();
            if (nouns.Count == 0 || !Repository.IsItemAccessible(item, context))
                continue;

            var animate = item is ICanBeTalkedTo or IAmANamedPerson or ICanBeAttacked;
            var name = string.IsNullOrWhiteSpace(item.Name) ? nouns[0] : item.Name;
            var description = Describe(name, nouns) + (animate ? ", a creature" : "") + Where(item, context);
            candidates.Add(new PronounCandidate(UniqueId(Id(item.GetType().Name), ids), name, nouns, description,
                animate, item));
        }

        if (lit && context.CurrentLocation is LocationBase location)
            foreach (var scenery in location.SceneryItems)
            {
                var nouns = scenery.Nouns.Select(n => n.ToLowerInvariant()).Distinct().ToList();
                if (nouns.Count == 0 || candidates.Any(c => c.Nouns.Intersect(nouns).Any()))
                    continue;

                candidates.Add(new PronounCandidate(UniqueId(Id(nouns[0]), ids), nouns[0], nouns,
                    Describe(nouns[0], nouns), false));
            }

        // Take and drop remember the object by a noun only it answers to (OwnName). Other verbs remember the noun the
        // player typed, and older saved games an object's first noun, either of which another object can answer to
        // as well: "card" is the ID card's first noun and one of the kitchen access card's. The object whose first
        // noun it is comes first.
        var lastNoun = context.LastNoun?.ToLowerInvariant().Trim();
        var lastActedOn = string.IsNullOrEmpty(lastNoun)
            ? null
            : (candidates.FirstOrDefault(c => c.Nouns.Count > 0 && c.Nouns[0] == lastNoun) ??
               candidates.FirstOrDefault(c => c.Nouns.Contains(lastNoun)) ??
               candidates.FirstOrDefault(c => c.Name.Equals(lastNoun, StringComparison.OrdinalIgnoreCase)))?.Id;

        // The last noun the player used can be something no item backs: "examine house", then "enter it". Offered
        // as itself, so "it" can still mean it. On real turns this got back 51 of the 88 answers lost to rooms
        // whose house, door or forest is prose rather than an item or scenery.
        if (lastActedOn is null && !string.IsNullOrEmpty(lastNoun))
        {
            lastActedOn = UniqueId(Id(lastNoun), ids);
            candidates.Add(new PronounCandidate(lastActedOn, lastNoun, [lastNoun], lastNoun, false));
        }

        return new PronounQuery(command, context.LastInput, context.LastResponse, candidates, lastActedOn,
            ShownInside(candidates, lastActedOn, context.LastResponse));
    }

    /// <summary>
    ///     What is inside the thing the last command acted on, and named in the game's reply to it: the lunch and
    ///     the garlic, after "Opening the brown sack reveals a lunch, and a clove of garlic."
    /// </summary>
    private static List<string> ShownInside(List<PronounCandidate> candidates, string? lastActedOn, string? response)
    {
        var container = candidates.FirstOrDefault(c => c.Id == lastActedOn)?.Item;
        if (container is null || string.IsNullOrWhiteSpace(response))
            return [];

        var said = $" {Regex.Replace(response.ToLowerInvariant(), "[^a-z0-9']+", " ")} ";
        return candidates
            .Where(c => ReferenceEquals(c.Item?.CurrentLocation, container) && c.Nouns.Any(n => said.Contains($" {n} ")))
            .Select(c => c.Id)
            .ToList();
    }

    /// <summary>"mailbox", or "brass lantern (also called lamp, lantern)".</summary>
    internal static string Describe(string name, IReadOnlyList<string> nouns)
    {
        var others = nouns.Where(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase)).Take(4).ToList();
        return others.Count == 0 ? name : $"{name} (also called {string.Join(", ", others)})";
    }

    private static string Where(IItem item, IContext context)
    {
        for (var holder = item.CurrentLocation; holder is not null; holder = (holder as IItem)?.CurrentLocation)
            if (ReferenceEquals(holder, context))
                return ", which you are carrying";

        return item.CurrentLocation is IItem container ? $", in the {container.Name}" : "";
    }

    /// <summary>A readable id from a type name or noun: <c>BrownSack</c> is <c>brown_sack</c>.</summary>
    private static string Id(string text) =>
        Regex.Replace(WordBoundary().Replace(text, "_$1").ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');

    private static string UniqueId(string id, HashSet<string> taken)
    {
        if (id.Length == 0)
            id = "object";
        var unique = id;
        for (var n = 2; !taken.Add(unique); n++)
            unique = $"{id}_{n}";
        return unique;
    }
}
