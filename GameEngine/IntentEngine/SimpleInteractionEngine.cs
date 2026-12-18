using System.Diagnostics;
using CloudWatch.Model;
using Model;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Interface;
using Model.Item;
using Utilities;

namespace GameEngine.IntentEngine;

/// <summary>
/// Represents an engine responsible for processing simple interaction intents
/// in the game's context. This engine utilizes an ItemProcessorFactory for handling
/// interactions with various game items. Implements IIntentEngine for processing intents.
/// </summary>
internal class SimpleInteractionEngine(IItemProcessorFactory itemProcessorFactory) : IIntentEngine
{
    /// <summary>
    ///     Which branch of <see cref="Process" /> produced the response, for the turn log (issue #578).
    ///     Read by the engine straight after <see cref="Process" /> returns — a fresh instance is built
    ///     per turn, so there is nothing to reset. Stays <see cref="TurnTerminalPath.Handled" /> unless
    ///     one of the no-handler deflections below fires.
    /// </summary>
    internal TurnTerminalPath TerminalPath { get; private set; } = TurnTerminalPath.Handled;

    public async Task<(InteractionResult? resultObject, string ResultMessage)>
        Process(IntentBase intent, IContext context, IGenerationClient generationClient)
    {
        if (intent is not SimpleIntent simpleInteraction)
            throw new ArgumentException();

        Debug.WriteLine(intent);
        context.LastNoun = simpleInteraction.Noun ?? "";

        // "them" tracks only a contiguous run of take/drop commands; any other interaction (examine,
        // open, push, ...) ends that group, mirroring how LastNoun is overwritten every turn. Without
        // this, an item taken long ago would be swept into a later "drop them" (issue #248).
        var verb = simpleInteraction.Verb?.ToLowerInvariant().Trim() ?? string.Empty;
        if (!Verbs.TakeVerbs.Contains(verb) && !Verbs.DropVerbs.Contains(verb))
            context.LastNouns = [];

        DisambiguationInteractionResult? requireDisambiguation = CheckDisambiguation(simpleInteraction, context);
        if (requireDisambiguation is not null)
            return (requireDisambiguation, requireDisambiguation.InteractionMessage);

        // Turning on a light source should supersede all of this. Check the noun
        bool refersToALightSource = Repository.GetItemInScope(simpleInteraction.Noun, context) is IAmALightSourceThatTurnsOnAndOff;

        // Dropping something you are holding needs no light: the original only says "too dark" when it can't
        // find the object, and what you carry is always found (zork1/gparser.zil:1119-1132). The live AI's
        // DropIntent never passed through this guard; a deterministic "drop sword" does, so it was refused.
        bool droppingSomethingHeld = Verbs.DropVerbs.Contains(verb) &&
                                     Repository.GetItemInInventory(simpleInteraction.Noun, context) is not null;

        // If it's dark, you can interact with items in your possession that are light sources that can be
        // turned on, but not any items in the room.
        if (context.ItIsDarkHere && !refersToALightSource && !droppingSomethingHeld)
            return (null, "It's too dark to see! ");

        // Ask the context if it knows what to do with this interaction. Usually, this will only 
        // be true if there is an available interaction with one of the items in inventory. 
        var locationInteraction =
            await context.CurrentLocation!.RespondToSimpleInteraction(simpleInteraction, context, generationClient, itemProcessorFactory);

        // We got a meaningful interaction in the location that changed the state of the game
        if (locationInteraction.InteractionHappened)
            return (locationInteraction, locationInteraction.InteractionMessage + Environment.NewLine);

        var contextInteraction = await context.RespondToSimpleInteraction(simpleInteraction, generationClient, itemProcessorFactory);

        // We got a meaningful interaction from one of the items in inventory that changed the state of the game
        if (contextInteraction.InteractionHappened)
            return (contextInteraction, contextInteraction.InteractionMessage + Environment.NewLine);

        // The noun was present in the given LOCATION, but the verb applied to
        // it has no meaning in the story. I.E: push the sword...that will accomplish nothing. 
        if (locationInteraction is NoVerbMatchInteractionResult noVerb)
        {
            TerminalPath = TurnTerminalPath.NoMatchingVerbForNounInLocation;
            return (locationInteraction,
                await GetGeneratedNoMatchingVerbResponse(noVerb.Noun, noVerb.Verb, simpleInteraction.OriginalInput,
                    generationClient, context));
        }

        // The noun was present in INVENTORY but the verb applied to
        // it has no meaning in the story. I.E: push the sword...that will accomplish nothing.
        if (contextInteraction is NoVerbMatchInteractionResult noVerbContext)
        {
            TerminalPath = TurnTerminalPath.NoMatchingVerbForNounInInventory;
            return (contextInteraction, await GetGeneratedNoMatchingVerbResponse(noVerbContext.Noun, noVerbContext.Verb,
                simpleInteraction.OriginalInput,
                generationClient,
                context));
        }

        // The noun exists in the game, but is not currently present. It might be in another location
        // or is hidden inside something else (like the leaflet in the mailbox)
        if (Repository.ItemExistsInTheStory(simpleInteraction.Noun))
        {
            TerminalPath = TurnTerminalPath.NounNotPresent;
            return (null, await GetGeneratedNounNotPresentResponse(simpleInteraction.Noun, generationClient, context));
        }

        // There is no matching noun at all, anywhere in the game. The user might have
        // talked about a unicorn, a bottle of tequila or some other meaningless item.
        TerminalPath = TurnTerminalPath.NounNotInTheStory;
        return (null, await GetGeneratedNoOpResponse(simpleInteraction.OriginalInput ?? "", generationClient, context));
    }

    private static DisambiguationInteractionResult? CheckDisambiguation(SimpleIntent intent, IContext context)
    {
        return NounDisambiguator.Check(intent.MatchNounAndAdjective, context, intent.Verb + " {0}");
    }

    private static async Task<string> GetGeneratedNoMatchingVerbResponse(string? noun, string verb,
        string? playerInput, IGenerationClient generationClient, IContext context)
    {
        var location = context.CurrentLocation.GetDescriptionForGeneration(context);

        // Issue #609: the narrator gets the player's own words and the game's last reply, not just the
        // parsed verb. An answer like "no, it's terrible" to a question in that reply can be parsed into
        // a verb on something here; told only "<verb> the <noun>", the narrator could not hear the answer.
        var previousReply = context.LastResponse;

        // We only get here because a verb landed on something present but no processor handled it, so
        // we MUST narrate a no-effect interaction rather than returning a blank line. Two ways the
        // noun can be unusable here previously short-circuited to "" and printed a blank line (#282):
        //
        //   * The noun is empty (a verb-only NoVerbMatch). Fall back to the generic "that command
        //     does nothing" narration, which needs no noun.
        //   * GetItemInScope can't resolve the noun even though it matched a present object - e.g. the
        //     escape-pod BulkheadDoor, one shared instance seeded into both Deck Nine and the Escape
        //     Pod, whose CurrentLocation is the pod even while you stand on Deck Nine, so the
        //     accessibility check rejects it. The resolved item is only needed to pick the
        //     person-specific prompt; when it is null we use the generic "verb has no effect"
        //     narration.
        Request request;
        if (string.IsNullOrEmpty(noun))
        {
            request = new CommandHasNoEffectOperationRequest(location,
                string.IsNullOrWhiteSpace(playerInput) ? verb : playerInput, previousReply);
        }
        else
        {
            IItem? item = Repository.GetItemInScope(noun, context);
            request = item is IAmANamedPerson
                ? new VerbHasNoEffectOnAPersonOperationRequest(location, noun, verb, item.GenericDescription(context.CurrentLocation))
                : new VerbHasNoEffectOperationRequest(location, noun, verb, playerInput, previousReply);
        }

        return await generationClient.GenerateNarration(request, context.SystemPromptAddendum) + Environment.NewLine;
    }

    private static async Task<string> GetGeneratedNounNotPresentResponse(string? noun,
        IGenerationClient generationClient, IContext context)
    {
        var request = new NounNotPresentOperationRequest(context.CurrentLocation.GetDescriptionForGeneration(context), noun);
        var result = await generationClient.GenerateNarration(request, context.SystemPromptAddendum) + Environment.NewLine;
        return result;
    }

    private static async Task<string> GetGeneratedNoOpResponse(string input, IGenerationClient generationClient,
        IContext context)
    {
        var request = new CommandHasNoEffectOperationRequest(
            context.CurrentLocation.GetDescriptionForGeneration(context), input, context.LastResponse);
        var result = await generationClient.GenerateNarration(request, context.SystemPromptAddendum) + Environment.NewLine;
        return result;
    }
}