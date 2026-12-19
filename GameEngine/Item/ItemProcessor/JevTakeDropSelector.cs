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

        var questions = candidates.Select((item, i) => (ids[i], JevQuestion.Noul(
                $"Does the player's command ask to {verb} the {Describe(item, context)}?",
                $"Yes: the command names this object, or it is covered by \"all\", \"everything\" or a group the " +
                "object belongs to (\"the tools\", \"the weapons\"), and the command does not exclude it.",
                "No: the command does not ask for this object, or excludes it (\"except\", \"but\", \"not\"), or " +
                "excludes the container it is in (leaving out a bottle leaves out what is inside it), or only names " +
                "something it holds or something next to it.")))
            .ToDictionary(q => q.Item1, q => q.Item2);

        var answers = await jev.AskAsync(Feature, new { command, verb, objects }, questions, model);
        if (answers is null)
            return null;

        return candidates
            .Where((_, i) => answers[ids[i]].Noul >= SelectAtOrAbove)
            .Select(item => NounThatFinds(item, verb, context))
            .ToArray();
    }

    /// <summary>"brass lantern (also called lamp, lantern), in the trophy case".</summary>
    private static string Describe(IItem item, IContext context)
    {
        var nouns = item.NounsForMatching.Select(n => n.ToLowerInvariant()).Distinct().ToList();
        var name = string.IsNullOrWhiteSpace(item.Name) ? nouns[0] : item.Name.ToLowerInvariant();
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
