using GameEngine.Pronouns;
using Model.Interface;
using Model.Item;
using ZorkAI.Jev;

namespace GameEngine.Item.ItemProcessor;

/// <summary>
///     Decides which objects a take or drop command means by asking Jev one yes/no question per object the
///     player could actually mean: for take, what is in reach and not already held; for drop, what is held.
///     Unlike the GPT list parser, which reads a room description and writes noun phrases back, every answer
///     here is a real object in the game, so nothing can name fixed scenery from the prose or an item that
///     is not there.
///     <para>
///     Returns null when Jev gives no answer, so the caller falls back to the GPT list parser exactly as
///     before.
///     </para>
/// </summary>
public sealed class JevTakeDropSelector(IJevClient jev, string model = JevTakeDropSelector.Model)
{
    public const string Feature = "take-drop-selector";

    /// <summary>The model the threshold was measured on. Move it only after rerunning the Jev take/drop tests.</summary>
    public const string Model = "jev-1.16.0";

    /// <summary>P(yes) an object needs to be taken or dropped.</summary>
    public const double SelectAtOrAbove = 0.5;

    public Task<string[]?> SelectToTake(string command, IContext context) =>
        Select(command, "take", TakeCandidates(context), context);

    public Task<string[]?> SelectToDrop(string command, IContext context) =>
        Select(command, "drop", context.Items.ToList(), context);

    /// <summary>
    ///     Everything in reach that could be picked up and is not already in the player's hands: the room, and open
    ///     containers anywhere. Objects that can never be taken (a window, a table) are not offered: the game would
    ///     refuse them anyway, and "take all" must not sweep them up. A command that names one still gets its own
    ///     refusal, because an empty answer makes the caller look the player's noun up directly.
    /// </summary>
    internal static List<IItem> TakeCandidates(IContext context)
    {
        var items = new List<IItem>(context.GetAllItemsRecursively ?? []);
        if (!context.ItIsDarkHere && context.CurrentLocation is ICanContainItems room)
            items.AddRange(room.GetAllItemsRecursively ?? []);

        return items
            .Distinct()
            .Where(item => item is ICanBeTakenAndDropped && !context.Items.Contains(item))
            .Where(item => item.NounsForMatching.Length > 0 && Repository.IsItemAccessible(item, context))
            .ToList();
    }

    private async Task<string[]?> Select(string command, string verb, List<IItem> candidates, IContext context)
    {
        if (candidates.Count == 0)
            return [];

        var ids = candidates.Select((_, i) => $"o{i}").ToList();
        var objects = candidates.Select((item, i) => new { id = ids[i], name = Describe(item, context) }).ToList();
        var pronouns = WhatPronounsMean(command, candidates, context);

        var questions = candidates.Select((item, i) => (ids[i], JevQuestion.Noul(
                $"Does the player's command ask to {verb} the {Describe(item, context)}?{pronouns}",
                $"Yes: the command names this object, or it is covered by \"all\", \"everything\" or a group the " +
                "object belongs to (\"the tools\", \"the weapons\"), and the command does not exclude it.",
                "No: the command does not ask for this object, or excludes it (\"except\", \"but\", \"not\"), or " +
                "excludes the container it is in (leaving out a bottle leaves out what is inside it), or only names " +
                "something it holds or something next to it.")))
            .ToDictionary(q => q.Item1, q => q.Item2);

        var answers = await jev.AskAsync(Feature,
            new { command, verb, objects, previous_command = context.LastInput, game_response = context.LastResponse },
            questions, model);
        if (answers is null)
            return null;

        return candidates
            .Where((_, i) => answers[ids[i]].Noul >= SelectAtOrAbove)
            .Select(item => NounThatFinds(item, verb, context))
            .ToArray();
    }

    /// <summary>
    ///     Issue #626: what "them" and "it" refer to, said outright, as " In this command, "them" means the brown sack
    ///     and the bottle." Told only "drop them" and what the player holds, Jev reads "them" as everything held, so
    ///     "take sack. take bottle. drop them" dropped the lamp too. The game already knows: "them" is the run of takes
    ///     and drops the player just made (<see cref="IContext.LastNouns" />), "it" the last object they handled
    ///     (<see cref="IContext.LastNoun" />). Only objects among the candidates are named; when none is, nothing is
    ///     said, rather than tell Jev a pronoun means something it cannot see.
    /// </summary>
    private static string WhatPronounsMean(string command, List<IItem> candidates, IContext context)
    {
        var said = PronounSlots.Find(command).Select(p => p.Word).ToHashSet();
        var meanings = new List<string>();

        foreach (var word in said.Where(PronounSlots.Plural.Contains))
            if (Named(context.LastNouns) is { Count: > 0 } them)
                meanings.Add($"\"{word}\" means {Join(them)}");

        foreach (var word in said.Where(w => w is "it" or "this" or "that"))
            if (Named([context.LastNoun]) is { Count: > 0 } it)
                meanings.Add($"\"{word}\" means {Join(it)}");

        return meanings.Count == 0 ? "" : $" In this command, {string.Join(", and ", meanings)}, and nothing else.";

        List<IItem> Named(IEnumerable<string?> nouns) =>
            nouns.Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => candidates.FirstOrDefault(c =>
                    c.NounsForMatching.Contains(n!.Trim(), StringComparer.OrdinalIgnoreCase)))
                .OfType<IItem>()
                .Distinct()
                .ToList();

        string Join(List<IItem> items)
        {
            var names = items.Select(item => $"the {NameOf(item)}").ToList();
            return names.Count == 1 ? names[0] : $"{string.Join(", ", names[..^1])} and {names[^1]}";
        }
    }

    private static string NameOf(IItem item) =>
        string.IsNullOrWhiteSpace(item.Name) ? item.NounsForMatching[0].ToLowerInvariant() : item.Name.ToLowerInvariant();

    /// <summary>"brass lantern (also called lamp, lantern), in the trophy case".</summary>
    private static string Describe(IItem item, IContext context)
    {
        var nouns = item.NounsForMatching.Select(n => n.ToLowerInvariant()).Distinct().ToList();
        var name = NameOf(item);
        var others = nouns.Where(n => n != name).Take(4).ToList();
        var described = others.Count == 0 ? name : $"{name} (also called {string.Join(", ", others)})";

        if (item.CurrentLocation is IItem container)
            return $"{described}, in the {container.Name?.ToLowerInvariant() ?? container.NounsForMatching.FirstOrDefault()}";
        return described;
    }

    /// <summary>
    ///     A noun the take/drop code will resolve back to this very item: the caller looks names up again, and
    ///     two items can share a noun ("card"), so the first noun that finds this item wins.
    /// </summary>
    private static string NounThatFinds(IItem item, string verb, IContext context)
    {
        Func<string, IItem?> find = verb == "drop"
            ? noun => Repository.GetItemInInventory(noun, context)
            : noun => Repository.GetItemInScope(noun, context);

        return item.NounsForMatching
                   .OrderByDescending(noun => noun.Length)
                   .FirstOrDefault(noun => ReferenceEquals(find(noun), item))
               ?? item.NounsForMatching[0];
    }
}
