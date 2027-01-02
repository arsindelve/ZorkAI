using System.Text.RegularExpressions;
using GameEngine.Location;
using GameEngine.Pronouns;
using Model.Interface;
using Model.Item;
using ZorkAI.Jev;

namespace GameEngine.Item.ItemProcessor;

/// <summary>What a take or drop command asks for.</summary>
/// <param name="Items">The objects it asks for.</param>
/// <param name="Missing">The names of things it asks for that the player can't take or drop because they aren't here.</param>
/// <param name="OneObject">
///     The player wants a single object. With more than one in <paramref name="Items" />, the words fit several and only
///     the player can say which.
/// </param>
/// <param name="SomethingUnknown">It also asks for something the game has no such thing as ("the spaceship").</param>
public sealed record TakeDropChoice(IReadOnlyList<IItem> Items, IReadOnlyList<string> Missing, bool OneObject,
    bool SomethingUnknown);

/// <summary>
///     Decides which objects a take or drop command means by asking Jev one yes/no question per object the
///     player could actually mean, one per thing they name that isn't here, one on whether they want a
///     single object, and one on whether they also want something the game has never heard of.
///     Unlike the GPT list parser, which reads a room description and writes noun phrases back, every answer
///     here is a real object in the game, so nothing can name fixed scenery from the prose.
///     <para>
///     Jev knows only what it is told, so this class is about telling it the facts the game has: what is in reach, what
///     the pronouns mean, and which names belong to something else. It never overrules an answer.
///     </para>
///     <para>
///     Returns null when Jev gives no answer, so the caller falls back to the GPT list parser exactly as
///     before.
///     </para>
/// </summary>
public sealed partial class TakeDropSelector(IJevClient jev, string model = TakeDropSelector.Model)
{
    public const string Feature = "take-drop-selector";

    /// <summary>The model the threshold was measured on. Move it only after rerunning the Jev take/drop tests.</summary>
    public const string Model = "jev-1.16.0";

    /// <summary>P(yes) an answer needs to count as yes.</summary>
    public const double YesAtOrAbove = 0.5;

    private const string One = "one";
    private const string Unknown = "unknown";

    private const string Yes =
        "Yes: the command names this object, or means it by a pronoun such as \"it\" or \"them\", even if the same name " +
        "fits another object here just as well, or it is covered by \"all\", \"everything\" or a group the object " +
        "belongs to (\"the tools\", \"the weapons\"), and the command does not exclude it.";

    private const string No =
        "No: the command does not ask for this object, or asks for a group it does not belong to, or excludes it " +
        "(\"except\", \"but\", \"not\"), or only names something it holds, something it is in or something next to it.";

    private const string NoToMissing =
        "No: the command excludes it (\"except\", \"but\", \"not\"), or only names it as something another object is in, " +
        "on or next to.";

    [GeneratedRegex("[^a-z0-9'-]+")]
    private static partial Regex BetweenWords();

    public Task<TakeDropChoice?> SelectToTake(string command, IContext context, PronounMeanings? pronouns = null) =>
        Select("take", pronouns?.Command ?? command, context, pronouns, WhatCouldBeTaken);

    public Task<TakeDropChoice?> SelectToDrop(string command, IContext context, PronounMeanings? pronouns = null) =>
        Select("drop", pronouns?.Command ?? command, context, pronouns, (held, _) => held.Items);

    /// <summary>
    ///     The objects a take (or a drop) could mean, each on a line as Jev is told of it, pronouns included, and what
    ///     else the command names that is not one of them. For the GPT list parser, which answers in names: it used to
    ///     be shown the room's prose and named the rug.
    /// </summary>
    internal static (IReadOnlyList<(IItem Item, string Name, string Line)> Objects, string Also) Listing(bool take,
        string command, IContext context, PronounMeanings? pronouns)
    {
        var names = NamesIn(command, context);
        var items = (take ? WhatCouldBeTaken(context, names).Distinct() : context.Items).ToList();
        var missing = names.Except(items.SelectMany(NamesOf)).ToList();
        return (items.Select(item => (item, NameOf(item), Line(item))).ToList(), WhatElseThereIs(missing).Trim());

        string Line(IItem item)
        {
            var facts = WhatPronounsMean(item, pronouns);
            return facts.Length == 0 ? Describe(item) : $"{Describe(item)}.{facts}";
        }
    }

    private async Task<TakeDropChoice?> Select(string verb, string command, IContext context, PronounMeanings? pronouns,
        Func<IContext, IReadOnlySet<string>, IEnumerable<IItem>> whatCouldBeMeant)
    {
        var names = NamesIn(command, context);
        var items = whatCouldBeMeant(context, names).Distinct().ToList();
        var missing = names.Except(items.SelectMany(NamesOf)).ToList();
        if (items.Count == 0 && missing.Count == 0)
            return new TakeDropChoice([], [], false, false);

        var others = WhatElseThereIs(missing);
        var questions = new Dictionary<string, JevQuestion>
        {
            [One] = JevQuestion.Noul($"Is the player asking to {verb} exactly one object?",
                "One: a single thing, in the singular (\"the card\", \"a sword\", \"it\"), even if several objects here " +
                "would fit the words.",
                "More than one: several things, \"all\", \"everything\", \"both\", a plural or a group (\"the cards\", " +
                "\"the weapons\")."),
            [Unknown] = JevQuestion.Noul(
                $"Is there something the player's command asks to {verb} that none of the listed objects could be?",
                "Yes: it names such a thing, for example one that does not exist here at all.",
                "No: all it asks for is listed, or it only mentions the other thing as a place, a container, a tool or an " +
                "exclusion (\"except\", \"but\", \"not\").")
        };
        for (var i = 0; i < items.Count; i++)
            questions[$"o{i}"] = JevQuestion.Noul($"Does the player's command ask to {verb} the {Describe(items[i])}?" +
                                                  WhatPronounsMean(items[i], pronouns) +
                                                  WhoseNameItIs(items[i], names, items) + others, Yes, No);
        for (var i = 0; i < missing.Count; i++)
            questions[$"m{i}"] = JevQuestion.Noul($"Does the player's command ask to {verb} the {missing[i]}?",
                $"Yes: the words of the command ask to {verb} it, whether or not it is here.", NoToMissing);

        var objects = items.Select((item, i) => new { id = $"o{i}", name = Describe(item) })
            .Concat(missing.Select((name, i) => new { id = $"m{i}", name })).ToList();
        var answers = await jev.AskAsync(Feature, new { command, verb, objects, game_response = context.LastResponse },
            questions, model);
        if (answers is null)
            return null;

        return new TakeDropChoice(
            items.Where((_, i) => IsYes($"o{i}")).ToList(),
            missing.Where((_, i) => IsYes($"m{i}")).ToList(),
            IsYes(One),
            IsYes(Unknown));

        bool IsYes(string question) => answers[question].Noul >= YesAtOrAbove;
    }

    /// <summary>
    ///     What a take command could mean: what is in the room, open containers there included, then what the player
    ///     already has.
    ///     <para>
    ///     Some things are offered only when the command names them, so that "take all" does not sweep them up: objects
    ///     that can never be taken (a rug, whose refusal the player should still hear), what someone here is holding, and
    ///     what the player already has. That last is for "take the lunch" from the sack in hand, and only when nothing in
    ///     the room goes by the name: "take card" is the one the robot is holding out, not the one in the player's pocket.
    ///     </para>
    /// </summary>
    private static IEnumerable<IItem> WhatCouldBeTaken(IContext context, IReadOnlySet<string> names)
    {
        var here = context.ItIsDarkHere ? [] : InReach(context.CurrentLocation as ICanContainItems, context);
        var heldBySomeone = here.OfType<ICanHoldItems>().Select(someone => someone.ItemBeingHeld).OfType<IItem>().ToList();

        var inTheRoom = here
            .Where(item => item is ICanBeTakenAndDropped || IsNamed(item))
            .Concat(heldBySomeone.Where(IsNamed))
            .ToList();
        var namesInTheRoom = inTheRoom.SelectMany(NamesOf).ToHashSet();

        return inTheRoom.Concat(InReach(context, context)
            .Where(item => NamesOf(item).Any(name => names.Contains(name) && !namesInTheRoom.Contains(name))));

        bool IsNamed(IItem item) => NamesOf(item).Any(names.Contains);
    }

    private static List<IItem> InReach(ICanContainItems? place, IContext context) =>
        (place?.GetAllItemsRecursively ?? [])
        .Where(item => item.NounsForMatching.Length > 0 && Repository.IsItemAccessible(item, context))
        .ToList();

    private static IEnumerable<string> NamesOf(IItem item) =>
        item.NounsForMatching.Concat(item.NounsForPreciseMatching).Select(noun => noun.ToLowerInvariant().Trim());

    /// <summary>
    ///     The names of things in the command, longest first at each word: "drop lower card" names the lower card, and so
    ///     not the ID card that goes by plain "card" (issues #502 and #536). The names are the whole game's, not just
    ///     those of things the player has come across, and this room's scenery.
    /// </summary>
    private static HashSet<string> NamesIn(string command, IContext context)
    {
        var scenery = (context.CurrentLocation as LocationBase)?.SceneryItems.SelectMany(s => s.Nouns) ?? [];
        var known = Repository.GetItemNames(context.Game.GameName)
            .Concat(scenery.Select(noun => noun.ToLowerInvariant().Trim()))
            .Concat(InReach(context.CurrentLocation as ICanContainItems, context).SelectMany(NamesOf))
            .Concat(InReach(context, context).SelectMany(NamesOf))
            .ToHashSet();
        var longest = known.Max(name => name.Split(' ').Length);

        var words = BetweenWords().Split(command.ToLowerInvariant()).Where(word => word.Length > 0).ToArray();
        var found = new HashSet<string>();
        for (var start = 0; start < words.Length;)
        {
            var length = Enumerable.Range(1, Math.Min(longest, words.Length - start)).Reverse()
                .FirstOrDefault(n => known.Contains(string.Join(' ', words.Skip(start).Take(n))));
            if (length > 0)
                found.Add(string.Join(' ', words.Skip(start).Take(length)));
            start += Math.Max(length, 1);
        }

        return found;
    }

    /// <summary>
    ///     Whether each pronoun means this object, said outright. Said object by object because a name would not do: "it"
    ///     can be the ID card, whose name "card" the kitchen card next to it also goes by.
    /// </summary>
    private static string WhatPronounsMean(IItem item, PronounMeanings? pronouns) =>
        string.Concat((pronouns?.Objects ?? new Dictionary<string, IReadOnlyList<IItem>>())
            .Select(p => $" In this command, \"{p.Key}\" " + (p.Value.Contains(item)
                ? "means this object."
                : "does not mean this object.")));

    /// <summary>
    ///     "take gold", with the pot of gold beside the solid-gold coffin: "gold" is the pot's name, and the coffin has
    ///     it only inside "gold coffin". Jev, not told which, put the coffin just under a yes and now and then over it,
    ///     and the game asked which one. Said only of a word that is another listed object's whole name and no more
    ///     than part of this one's; two lanterns that both answer to "lantern" are still both meant.
    /// </summary>
    private static string WhoseNameItIs(IItem item, IReadOnlySet<string> names, IReadOnlyList<IItem> items)
    {
        var own = NamesOf(item).ToHashSet();
        return string.Concat(names
            .Where(name => !own.Contains(name) && own.Any(mine => mine.Split(' ', '-').Contains(name)))
            .Select(name => (name, others: items.Where(other => other != item && NamesOf(other).Contains(name)).ToList()))
            .Where(word => word.others.Count > 0)
            .Select(word => $" \"{word.name}\" is a name of the {string.Join(" and the ", word.others.Select(NameOf))} " +
                            "here, and only part of a name of this object."));
    }

    /// <summary>
    ///     Issues #502 and #536: told only of the ID card, Jev takes "drop lower card" for it: it cannot know that name
    ///     belongs to something else.
    /// </summary>
    private static string WhatElseThereIs(IReadOnlyList<string> missing) => missing.Count == 0
        ? ""
        : $" The game also has {string.Join(" and ", missing.Select(name => $"a \"{name}\""))}, which " +
          $"{(missing.Count == 1 ? "is" : "are")} not one of these.";

    /// <summary>"brass lantern (also called lamp, lantern), in the trophy case".</summary>
    private static string Describe(IItem item)
    {
        var described = PronounScope.Describe(NameOf(item),
            item.NounsForMatching.Select(noun => noun.ToLowerInvariant()).Distinct().ToList());

        return item.CurrentLocation switch
        {
            ICanHoldItems someone and IItem holder when someone.ItemBeingHeld == item =>
                $"{described}, held by the {NameOf(holder)}",
            IItem container => $"{described}, in the {NameOf(container)}",
            _ => described
        };
    }

    private static string NameOf(IItem item) =>
        (string.IsNullOrWhiteSpace(item.Name) ? item.NounsForMatching.FirstOrDefault() ?? "" : item.Name)
        .ToLowerInvariant();
}
