using System.Text.RegularExpressions;
using GameEngine.Pronouns;
using Model.Interface;
using Model.Item;
using ZorkAI.Jev;

namespace GameEngine.Item.ItemProcessor;

/// <summary>
///     Decides which objects a take or drop command means by asking Jev one yes/no question per object the
///     player could actually mean: for take, what is in the room; for drop, what is held.
///     Unlike the GPT list parser, which reads a room description and writes noun phrases back, every answer
///     here is a real object in the game, so nothing can name fixed scenery from the prose or an item that
///     is not there.
///     <para>
///     Returns null when Jev gives no answer, so the caller falls back to the GPT list parser exactly as
///     before.
///     </para>
/// </summary>
public sealed class TakeDropSelector(IJevClient jev, string model = TakeDropSelector.Model)
{
    public const string Feature = "take-drop-selector";

    /// <summary>The model the threshold was measured on. Move it only after rerunning the Jev take/drop tests.</summary>
    public const string Model = "jev-1.16.0";

    /// <summary>P(yes) an object needs to be taken or dropped.</summary>
    public const double SelectAtOrAbove = 0.5;

    public Task<IReadOnlyList<IItem>?> SelectToTake(string command, IContext context) =>
        Select(command, "take", TakeCandidates(context, command), context);

    public Task<IReadOnlyList<IItem>?> SelectToDrop(string command, IContext context) =>
        Select(command, "drop", context.Items.ToList(), context);

    /// <summary>
    ///     What a take command could mean: what is in the room, open containers there included. Not what is inside a
    ///     container the player carries: "take all" leaves that alone, and Jev cannot tell that "take lower card" is
    ///     not the ID card in the player's pocket when the lower card isn't here (issue #536). A command that names
    ///     such a thing gets an empty answer, and the caller looks the player's noun up strictly.
    ///     <para>
    ///     Objects that can never be taken (a window, a rug) are offered only when the command names them: "take all"
    ///     must not sweep them up, but "take the rug and the sword" must still say why the rug stays. That explanation
    ///     is the object's own <see cref="IItem.CannotBeTakenDescription" />: one without it (the kitchen window) is
    ///     passed over in silence when named among others, as it always was.
    ///     </para>
    /// </summary>
    internal static List<IItem> TakeCandidates(IContext context, string command)
    {
        if (context.ItIsDarkHere || context.CurrentLocation is not ICanContainItems room)
            return [];

        return (room.GetAllItemsRecursively ?? [])
            .Distinct()
            .Where(item => item.NounsForMatching.Length > 0 && Repository.IsItemAccessible(item, context))
            .Where(item => item is ICanBeTakenAndDropped || item.NounsForMatching.Any(noun => Says(command, noun)))
            .ToList();
    }

    private static bool Says(string command, string noun) =>
        Regex.IsMatch(command, $@"\b{Regex.Escape(noun)}\b", RegexOptions.IgnoreCase);

    private async Task<IReadOnlyList<IItem>?> Select(string command, string verb, List<IItem> candidates,
        IContext context)
    {
        if (candidates.Count == 0)
            return [];

        var ids = candidates.Select((_, i) => $"o{i}").ToList();
        var objects = candidates.Select((item, i) => new { id = ids[i], name = Describe(item, context) }).ToList();
        var facts = WhatPronounsMean(command, candidates, context) + WhatElseIsNamed(command, candidates, context);

        var questions = candidates.Select((item, i) => (ids[i], JevQuestion.Noul(
                $"Does the player's command ask to {verb} the {Describe(item, context)}?{facts}",
                $"Yes: the command names this object, or it is covered by \"all\", \"everything\" or a group the " +
                "object belongs to (\"the tools\", \"the weapons\"), and the command does not exclude it.",
                "No: the command does not ask for this object, or excludes it (\"except\", \"but\", \"not\"), or " +
                "only names something it holds, something it is in or something next to it.")))
            .ToDictionary(q => q.Item1, q => q.Item2);

        var answers = await jev.AskAsync(Feature,
            new { command, verb, objects, previous_command = context.LastInput, game_response = context.LastResponse },
            questions, model);
        if (answers is null)
            return null;

        return candidates
            .Where((_, i) => answers[ids[i]].Noul >= SelectAtOrAbove)
            .ToList();
    }

    /// <summary>
    ///     Issue #626: what "them" and "it" refer to, said outright, as " In this command, "them" means the brown sack
    ///     and the bottle." Told only "drop them" and what the player holds, Jev reads "them" as everything held, so
    ///     "take sack. take bottle. drop them" dropped the lamp too. The game already knows: "them" is the run of takes
    ///     and drops the player just made (<see cref="IContext.LastNouns" />), "it" the last object they handled
    ///     (<see cref="IContext.LastNoun" />). Any other command in between ends the run ("examine sack"), and then
    ///     "them" is the last object too, as in the original, where THEM is a synonym of IT (zork1/gglobals.zil:44).
    ///     Without that, Jev went back to reading "them" as everything held. Only objects among the candidates are
    ///     named; when none is, nothing is said, rather than tell Jev a pronoun means something it cannot see.
    ///     <para>
    ///     Only "it" and "them". "this", "that", "these" and "those" are as often a determiner or the start of a
    ///     clause ("that bottle", "everything that is on the table"), which the pronoun resolver leaves as typed, so
    ///     those are the commands that arrive here with the word still in them. Saying it means the lamp the player
    ///     just dropped would make Jev pick the lamp.
    ///     </para>
    /// </summary>
    private static string WhatPronounsMean(string command, List<IItem> candidates, IContext context)
    {
        var said = PronounSlots.Find(command).Select(p => p.Word).ToHashSet();
        var meanings = new List<string>();

        if (said.Contains("them"))
        {
            var them = Named(context.LastNouns);
            if (them.Count == 0)
                them = Named([context.LastNoun]);
            if (them.Count > 0)
                meanings.Add($"\"them\" means {Join(them)}");
        }

        if (said.Contains("it") && Named([context.LastNoun]) is { Count: > 0 } it)
            meanings.Add($"\"it\" means {Join(it)}");

        return meanings.Count == 0 ? "" : $" In this command, {string.Join(", and ", meanings)}, and nothing else.";

        // The game remembers each object by its first noun, which another object can also answer to: "card" is the
        // ID card's first noun and one of the kitchen access card's. The object whose first noun it is comes first.
        List<IItem> Named(IEnumerable<string?> nouns) =>
            nouns.Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n!.Trim())
                .Select(n => candidates.FirstOrDefault(c =>
                                 string.Equals(c.NounsForMatching.FirstOrDefault(), n,
                                     StringComparison.OrdinalIgnoreCase))
                             ?? candidates.FirstOrDefault(c =>
                                 c.NounsForMatching.Contains(n, StringComparer.OrdinalIgnoreCase)))
                .OfType<IItem>()
                .Distinct()
                .ToList();

        string Join(List<IItem> items)
        {
            var names = items.Select(item => $"the {NameOf(item)}").ToList();
            return names.Count == 1 ? names[0] : $"{string.Join(", ", names[..^1])} and {names[^1]}";
        }
    }

    /// <summary>
    ///     Issues #502 and #536: the other things in the game the command names, said outright, as " The game also has
    ///     the lower elevator access card, which is not one of these." Jev sees only the candidates, so when the player
    ///     holds just the ID card, "drop lower card" seems to mean that card: it cannot know another one exists. Only
    ///     a name no candidate answers to counts; "card" alone does mean the ID card.
    /// </summary>
    private static string WhatElseIsNamed(string command, List<IItem> candidates, IContext context)
    {
        var candidateNouns = candidates.SelectMany(c => c.NounsForMatching).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var named = Repository.GetAllItems()
            .Except(candidates)
            .Where(item => item.NounsForPreciseMatching.Any(n => !candidateNouns.Contains(n) && Says(command, n)))
            .Select(item => $"the {Describe(item, context)}")
            .ToList();

        return named.Count == 0
            ? ""
            : $" The game also has {string.Join(" and ", named)}, which {(named.Count == 1 ? "is" : "are")} not one of these.";
    }

    private static string NameOf(IItem item) =>
        string.IsNullOrWhiteSpace(item.Name)
            ? item.NounsForMatching.FirstOrDefault()?.ToLowerInvariant() ?? ""
            : item.Name.ToLowerInvariant();

    /// <summary>"brass lantern (also called lamp, lantern), in the trophy case".</summary>
    private static string Describe(IItem item, IContext context)
    {
        var nouns = item.NounsForMatching.Select(n => n.ToLowerInvariant()).Distinct().ToList();
        var name = NameOf(item);
        var others = nouns.Where(n => n != name).Take(4).ToList();
        var described = others.Count == 0 ? name : $"{name} (also called {string.Join(", ", others)})";

        if (item.CurrentLocation is IItem container)
            return $"{described}, in the {NameOf(container)}";
        return described;
    }
}
