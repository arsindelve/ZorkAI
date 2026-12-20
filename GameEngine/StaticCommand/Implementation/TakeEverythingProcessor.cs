using GameEngine.Item.ItemProcessor;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Interface;
using Model.Item;

namespace GameEngine.StaticCommand.Implementation;

/// <summary>
///     Represents a processor for taking everything available in the current location.
/// </summary>
public class TakeEverythingProcessor : IGlobalCommand
{
    public async Task<string> Process(
        string? input,
        IContext context,
        IGenerationClient client,
        Runtime runtime
        )
    {
        // Issue #342 follow-up: "take all" is a global command matched before the AI parser ever
        // runs, so none of the TakeIntent/SimpleIntent darkness guards apply to it. Gate here too,
        // matching the established per-global-command convention (see LookProcessor.LookAround).
        if (context.ItIsDarkHere)
            return "It's too dark to see! ";

        var items = ((ICanContainItems)context.CurrentLocation).GetAllItemsRecursively;

        if (!items.Any(s => s is ICanBeTakenAndDropped || !string.IsNullOrEmpty(s.CannotBeTakenDescription)))
            return await client.GenerateNarration(new TakeAllNothingHere(), context.SystemPromptAddendum);
        
        return TakeAll(context, items!);
    }

    public static string TakeAll(IContext context, List<IItem?> items)
    {
        var sb = new StringBuilder();
        var taken = new List<string?>();
        foreach (var item in items.OfType<IItem>())
        {
            var result = TakeOrDropInteractionProcessor.TakeIt(context, item);

            // Furniture with nothing to say about being taken: nobody asked for it by name.
            if (result is NoNounMatchInteractionResult)
                continue;

            sb.AppendLine($"{item.Name}: {result.InteractionMessage.Trim()}");
            if (context.Items.Contains(item))
                taken.Add(item.NounsForMatching.FirstOrDefault());
        }

        // The items just taken become the "them" antecedent, so "take all. drop them" works (issue #248).
        context.RememberAntecedentNouns(taken, "take");
        return sb.ToString();
    }

    /// <summary>
    /// Takes multiple items, providing feedback for each item including those that don't exist or can't be taken.
    /// </summary>
    /// <param name="context">The game context containing the player's inventory and current location.</param>
    /// <param name="itemsWithNouns">A list of tuples containing the original noun from user input and the corresponding item (null if not found).</param>
    /// <param name="client">The generation client for AI-generated snarky responses.</param>
    /// <returns>A formatted string with the result of attempting to take each item.</returns>
    public static async Task<string> TakeAll(IContext context, List<(string noun, IItem? item)> itemsWithNouns, IGenerationClient client)
    {
        var sb = new StringBuilder();
        foreach (var (noun, item) in itemsWithNouns)
        {
            // TakeIt is the one way to take something: the dark, closed containers, the player's load and whatever the
            // object or its container does about it (the trophy case takes its points back) apply to a batch too.
            var result = TakeOrDropInteractionProcessor.TakeIt(context, item);
            var message = result is NoNounMatchInteractionResult
                ? await client.GenerateNarration(new TakeSomethingThatIsNotPortable(noun), context.SystemPromptAddendum)
                : result.InteractionMessage;
            sb.AppendLine($"{item?.Name ?? noun}: {message.Trim()}");
        }

        return sb.ToString();
    }
}
