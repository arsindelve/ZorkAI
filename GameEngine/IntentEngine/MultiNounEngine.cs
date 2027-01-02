using CloudWatch.Model;
using GameEngine.Item.ItemProcessor;
using GameEngine.Item.MultiItemProcessor;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Interface;
using Model.Item;
using Model.Movement;
using Utilities;

namespace GameEngine.IntentEngine;

/// <summary>
///     This is the engine for processing any multi-noun intents such as
///     "put thing1 in thing2" or "kill thing1 with sharp-thing-2"
/// </summary>
public class MultiNounEngine : IIntentEngine
{
    private readonly List<IMultiNounVerbProcessor> _processors = [new PutProcessor()];

    /// <summary>
    ///     Which branch of <see cref="Process" /> produced the response, for the turn log (issue #578).
    ///     Read by the engine straight after <see cref="Process" /> returns — a fresh instance is built
    ///     per turn, so there is nothing to reset. Stays <see cref="TurnTerminalPath.Handled" /> unless
    ///     one of the no-handler deflections below fires.
    /// </summary>
    internal TurnTerminalPath TerminalPath { get; private set; } = TurnTerminalPath.Handled;

    public async Task<(InteractionResult? resultObject, string ResultMessage)> Process(IntentBase intent,
        IContext context, IGenerationClient generationClient)
    {
        if (intent is not MultiNounIntent interaction)
            throw new ArgumentException();

        if (context.ItIsDarkHere)
            return (null, "It's too dark to see! ");

        // After a multi-noun interaction, we lose the ability to understand "it".
        context.LastNoun = "";

        var requireDisambiguation = CheckDisambiguation(interaction, context, interaction.MatchNounOne, interaction.NounOne, false);
        if (requireDisambiguation is not null)
            return (requireDisambiguation, requireDisambiguation.InteractionMessage);
        
        requireDisambiguation = CheckDisambiguation(interaction, context, interaction.MatchNounTwo, interaction.NounTwo, true);
        if (requireDisambiguation is not null)
            return (requireDisambiguation, requireDisambiguation.InteractionMessage);

        // Does the location itself have a positive interaction? 
        var result = await context.CurrentLocation.RespondToMultiNounInteraction(interaction, context);
        if (result?.InteractionHappened ?? false)
            return (result, result.InteractionMessage);

        // Do any of the items on the ground have a positive interaction? 
        if (context.CurrentLocation is ICanContainItems items)
            foreach (var nextItem in items.Items)
            {
                result = await nextItem.RespondToMultiNounInteraction(interaction, context);
                if (result?.InteractionHappened ?? false)
                    return (result, result.InteractionMessage);
            }

        // Do any of the items in inventory have a positive interaction? 
        foreach (var nextItem in context.Items)
        {
            result = await nextItem.RespondToMultiNounInteraction(interaction, context);
            if (result?.InteractionHappened ?? false)
                return (result, result.InteractionMessage);
        }

        if (PutOnTheFloor(interaction, context) is { } dropped)
            return (dropped, dropped.InteractionMessage);

        if (ThroughADoor(interaction, context) is { } direction)
            return await new MoveEngine().Process(new MoveIntent { Direction = direction }, context, generationClient);

        return await ProcessNonLocationTwoItemInteraction(context, generationClient, interaction);
    }

    private static readonly string[] GoingVerbs =
        [.. Verbs.MoveVerbs, "enter", "climb", "crawl", "squeeze", "step", "get", "jump", "slip"];

    private static readonly string[] ThroughPrepositions = ["through", "thru", "via", "by", "using"];

    /// <summary>
    ///     "enter the house through the window" is a walk, and the parser sometimes reads it as an action on two
    ///     things. Nothing answers for a house and a window together, so the turn went to the narrator and the player
    ///     stayed outside. The map says what it means: the first noun names where an exit of this room leads, and the
    ///     second is the door that exit goes through. Going that way lets the exit answer for itself, a shut window
    ///     included. Only a verb of going counts: "look at the house through the window" goes nowhere.
    /// </summary>
    private static Direction? ThroughADoor(MultiNounIntent interaction, IContext context)
    {
        if (!interaction.MatchVerb(GoingVerbs) ||
            !ThroughPrepositions.Contains(interaction.Preposition.ToLowerInvariant().Trim()))
            return null;

        var ways = DestinationNavigation.ResolveAllAdjacent(interaction.NounOne, context)
            .Where(way => context.CurrentLocation.Navigate(way.Direction, context)?.GatingItem is { } door &&
                          NounMatch.CouldName(door, interaction.NounTwo))
            .ToList();
        return ways.Count == 1 ? ways[0].Direction : null;
    }

    private static readonly string[] PutDownVerbs = ["put", "place", "set", "lay", "leave", "drop"];
    private static readonly string[] TheFloor = ["floor", "ground"];
    private static readonly string[] OnPrepositions = ["on", "onto", "upon", "to", "down"];

    /// <summary>
    ///     "put the egg on the floor" is a drop. The parser usually says so itself; when it reads the floor as a second
    ///     object instead, no object here goes by that name, and the turn went to the narrator with the egg still in
    ///     hand. A room or an object that has a floor of its own (the crack in the Admin corridor) has answered before
    ///     this, and a real object called "floor" is left to the ordinary two-object handling. Only an object counts:
    ///     the room's text saying "ground" ("A small leaflet is on the ground.") is not one.
    /// </summary>
    private static InteractionResult? PutOnTheFloor(MultiNounIntent interaction, IContext context)
    {
        if (!interaction.MatchVerb(PutDownVerbs) ||
            !TheFloor.Contains(interaction.NounTwo.ToLowerInvariant().Trim()) ||
            !OnPrepositions.Contains(interaction.Preposition.ToLowerInvariant().Trim()) ||
            IsItemHere(context, interaction.NounTwo).item is not null)
            return null;

        var item = Repository.GetItemInInventory(interaction.NounOne, context) ??
                   Repository.GetItemInScope(interaction.NounOne, context);
        return item is null ? null : TakeOrDropInteractionProcessor.DropIt(context, item);
    }

    private async Task<(InteractionResult? resultObject, string ResultMessage)> ProcessNonLocationTwoItemInteraction(
        IContext context,
        IGenerationClient generationClient,
        MultiNounIntent interaction)
    {
        // There is no matching noun one or noun two at all, anywhere in the game. The user might have
        // talked about a unicorn, a bottle of tequila or some other meaningless item. 
        if (!Repository.ItemExistsInTheStory(interaction.NounOne) &&
            !Repository.ItemExistsInTheStory(interaction.NounTwo))
        {
            TerminalPath = TurnTerminalPath.MultiNounNeitherNounInTheStory;
            return (null, await NarratorDeflections.NothingHappened(interaction.OriginalInput, generationClient, context));
        }

        var (nounOneExistsHere, itemOne) = IsItemHere(context, interaction.NounOne);
        var (nounTwoExistsHere, itemTwo) = IsItemHere(context, interaction.NounTwo);

        interaction.ItemOne = itemOne;
        interaction.ItemTwo = itemTwo;

        if (!nounOneExistsHere & nounTwoExistsHere)
        {
            if (itemTwo is IAmANamedPerson)
            {
                TerminalPath = TurnTerminalPath.MultiNounFirstNounMissingSecondIsAPerson;
                return (null, await GetGeneratedResponse<MissingFirstNounMultiNounWithPersonOperationRequest>(
                    interaction,
                    generationClient,
                    context));
            }

            TerminalPath = TurnTerminalPath.MultiNounFirstNounMissing;
            return (null, await GetGeneratedResponse<MissingFirstNounMultiNounOperationRequest>(interaction,
                generationClient,
                context));
        }

        if (nounOneExistsHere & !nounTwoExistsHere)
        {
            if (itemOne is IAmANamedPerson)
            {
                TerminalPath = TurnTerminalPath.MultiNounSecondNounMissingFirstIsAPerson;
                return (null, await GetGeneratedResponse<MissingSecondNounWithPersonMultiNounOperationRequest>(
                    interaction,
                    generationClient,
                    context));
            }

            TerminalPath = TurnTerminalPath.MultiNounSecondNounMissing;
            return (null, await GetGeneratedResponse<MissingSecondNounMultiNounOperationRequest>(interaction,
                generationClient,
                context));
        }

        if (!nounOneExistsHere & !nounTwoExistsHere)
        {
            TerminalPath = TurnTerminalPath.MultiNounBothNounsMissing;
            return (null, await GetGeneratedResponse<MissingBothNounsMultiNounOperationRequest>(interaction,
                generationClient,
                context));
        }

        // This indicates that one of the two items is not real, i.e. it's part of
        // the location description like the kitchen table. No real interaction is
        // possible.
        if (itemOne is null || itemTwo is null)
        {
            TerminalPath = TurnTerminalPath.MultiNounNounIsSceneryOnly;
            return (null, await GetGeneratedVerbNotUsefulResponse(interaction, generationClient,
                context));
        }

        // Let all the processors decide if they can handle this interaction. 
        foreach (var processor in _processors)
        {
            var result = processor.Process(interaction, context, itemOne,
                itemTwo);

            if (result is { InteractionHappened: true })
                return (result, result.InteractionMessage);
        }

        // If not positive interaction.....
        TerminalPath = TurnTerminalPath.MultiNounNoProcessorMatched;
        return (null, await GetGeneratedVerbNotUsefulResponse(interaction, generationClient,
            context));
    }

    private static (bool IsHere, IItem? item) IsItemHere(IContext context, string item)
    {
        // Issue #246: an adjective-qualified noun ("kitchen card", "good bedistor") must resolve to
        // the precise item, not the first raw-containment match (a shuttle "card" is contained in
        // "kitchen card"; a fused "bedistor" in "good bedistor"). Mirror the single-noun #244 fix by
        // giving the shared adjective-aware pass priority over the containment fallback below. The
        // existing inventory-first fallback is left untouched so plain, non-adjective nouns behave
        // exactly as before.
        //
        // Note the precise pass searches room-before-inventory (matching GetItemInScope), while the
        // fallback below stays inventory-before-room - intentional, and not a contradiction to
        // "fix": the two orders can only disagree when one noun is an exact precise-noun match on
        // two different in-scope items at once, and Process() runs CheckDisambiguation (over the
        // same scope) before we ever get here, so that collision is already turned into a "do you
        // mean..." prompt rather than a silent pick.
        var preciseMatch = Repository.GetPreciseMatchInScope(item, context);
        if (preciseMatch is not null)
            return (true, preciseMatch);

        var result = context.HasMatchingNoun(item);
        if (result.HasItem)
            return result;

        result = context.CurrentLocation.HasMatchingNoun(item);
        if (result.HasItem)
            return result;

        return
            (context.CurrentLocation.GetDescriptionForGeneration(context).ToLower().Contains(item.ToLowerInvariant()), null);
    }

    private async Task<string> GetGeneratedVerbNotUsefulResponse(MultiNounIntent interaction,
        IGenerationClient generationClient, IContext context)
    {
        Request request = new VerbHasNoEffectMultiNounOperationRequest(context.CurrentLocation.GetDescriptionForGeneration(context),
            interaction.NounOne, interaction.NounTwo, interaction.Preposition, interaction.Verb);

        if (interaction.ItemOne is IAmANamedPerson personOne)
            request = new VerbHasNoEffectMultiNounOperationItemOneIsAPersonRequest(
                context.CurrentLocation.GetDescriptionForGeneration(context),
                interaction.NounOne, interaction.NounTwo, interaction.Preposition, interaction.Verb,
                personOne.ExaminationDescription);

        if (interaction.ItemTwo is IAmANamedPerson personTwo)
            request = new VerbHasNoEffectMultiNounOperationItemTwoIsAPersonRequest(
                context.CurrentLocation.GetDescriptionForGeneration(context),
                interaction.NounOne, interaction.NounTwo, interaction.Preposition, interaction.Verb,
                personTwo.ExaminationDescription);

        var result = await generationClient.GenerateNarration(request, context.SystemPromptAddendum) + Environment.NewLine;
        return result;
    }

    private async Task<string> GetGeneratedResponse<T>(MultiNounIntent interaction,
        IGenerationClient generationClient, IContext context) where T : MultiNounRequest, new()
    {
        var request =
            new T
            {
                Location = context.CurrentLocation.GetDescriptionForGeneration(context),
                NounOne = interaction.NounOne,
                NounTwo = interaction.NounTwo,
                Preposition = interaction.Preposition,
                Verb = interaction.Verb,
                PersonOneDescription = interaction.ItemOne is IAmANamedPerson personOne
                    ? personOne.ExaminationDescription
                    : string.Empty,
                PersonTwoDescription = interaction.ItemTwo is IAmANamedPerson personTwo
                    ? personTwo.ExaminationDescription
                    : string.Empty
            };

        var result = await generationClient.GenerateNarration(request, context.SystemPromptAddendum) + Environment.NewLine;
        return result;
    }

    /// <param name="noun">The noun being asked about, which the answer replaces in the command.</param>
    /// <param name="isSecondNoun">
    ///     The second noun is replaced where it appears last, the first where it appears first: either can be part
    ///     of the other ("put the key in the key box").
    /// </param>
    private static DisambiguationInteractionResult? CheckDisambiguation(MultiNounIntent intent,
        IContext context, Func<string[], bool> matchFunction, string noun, bool isSecondNoun)
    {
        var input = intent.OriginalInput;
        var at = isSecondNoun
            ? input.LastIndexOf(noun, StringComparison.OrdinalIgnoreCase)
            : input.IndexOf(noun, StringComparison.OrdinalIgnoreCase);
        var template = at < 0 || noun.Length == 0 ? input : $"{input[..at]}{{0}}{input[(at + noun.Length)..]}";
        return NounDisambiguator.Check(matchFunction, context, template);
    }
}