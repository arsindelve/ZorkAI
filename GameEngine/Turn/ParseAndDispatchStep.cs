using CloudWatch.Model;
using GameEngine.IntentEngine;
using GameEngine.Item.ItemProcessor;
using GameEngine.StaticCommand.Implementation;
using Microsoft.Extensions.Logging;
using Model.AIParsing;
using Model.Interface;

namespace GameEngine.Turn;

/// <summary>
///     The last step: the parser breaks the command into its verb and noun(s), and the engine for that kind of
///     command runs it. It always ends the turn.
/// </summary>
internal sealed class ParseAndDispatchStep(
    ITurnHost host,
    IItemProcessorFactory itemProcessorFactory,
    IAITakeAndAndDropParser takeAndDropListParser,
    TakeDropSelector? takeDropSelector,
    GlobalCommandRunner globalCommands,
    PendingQuestion pendingQuestion) : ITurnStep
{
    public async Task<TurnResult?> Run(TurnState turn)
    {
        var parsedResult = await host.Parser.DetermineComplexIntentType(
            turn.Command,
            host.Context.CurrentLocation.GetDescription(host.Context),
            host.Memory.TurnLogSessionId
        );

        // The command now has nouns where its pronouns were, and a noun can fit two objects. Pass on which ones Jev
        // meant.
        parsedResult = parsedResult with { Pronouns = turn.Pronouns?.Meanings };

        parsedResult = PlayersNoun.Restore(parsedResult, turn.Command, host.Context);

        var (_, resultMessage) = await Dispatch(parsedResult, turn);

        // A look/inventory phrasing the AI parser recognizes but GlobalCommandFactory's static list
        // doesn't (e.g. "what is this place?") reaches LookProcessor/InventoryProcessor here instead
        // of the fast static path, so IsFreeCommand was (necessarily) false when the turn began -
        // Context.ProcessBeginningOfTurn() already ran as a real turn, and that can't
        // be undone without calling the AI parser before every turn, defeating the "cheap first, AI
        // fallback second" design this engine otherwise follows. What we CAN still do is skip the
        // end-of-turn survival-clock tick, which is what actually risks a hunger/sleep death from
        // checking your status - issue #354's core complaint - even though Context.Moves still
        // advances for this narrow AI-only-recognized case.
        var aiRecognizedFreeIntent = parsedResult is LookIntent or InventoryIntent;

        return TurnResult.Turn(resultMessage, aiRecognizedFreeIntent);
    }

    private async Task<(InteractionResult? resultObject, string? ResultMessage)> Dispatch(IntentBase parsedResult,
        TurnState turn)
    {
        var context = host.Context;
        var client = host.GenerationClient;

        host.Logger?.LogDebug($"Input was parsed as {parsedResult.GetType().Name}");

        // The Debug line above is not retained in production, which is exactly what made issue #540's
        // parser-shape defects so expensive to find. Record the shape on the turn log instead (#578).
        turn.ParsedIntent = IntentShapeDescriber.Describe(parsedResult);

        // Each arm gives the text to show and, when there is one, the result object behind it. The object
        // is how a "which one do you mean?" question reaches the pending question below.
        var result = parsedResult switch
        {
            GlobalCommandIntent intent => (null, await globalCommands.Run(intent, turn.Command)),

            NullIntent => (null, await NothingHappened(turn, TurnTerminalPath.NullIntent)),

            InventoryIntent => (null, await new InventoryProcessor().Process("", context, client, Runtime.Unknown)),

            LookIntent => (null, await new LookProcessor().Process("", context, client, Runtime.Unknown)),

            PromptIntent => (null, parsedResult.Message),

            // #256: the player ran multiple commands together on one line with no periods.
            // We don't execute them; the narrator asks them to separate commands with periods.
            MultipleCommandsIntent => (null,
                await NarratorDeflections.SeparateYourCommands(turn.Command!, client, context)),

            EnterSubLocationIntent subLocationIntent => await new EnterSubLocationEngine().Process(
                subLocationIntent, context, client),

            MoveIntent moveInteraction => await new MoveEngine().Process(moveInteraction, context, client),

            // Issue #268: "go to / walk to / enter <named room>" — resolve the name against the
            // current room's exits and walk there (one hop), or ask which one / refuse.
            GoToDestinationIntent goToIntent => await new DestinationNavigationEngine().Process(goToIntent,
                context, client),

            ExitSubLocationIntent exitSubLocationIntent => await new ExitSubLocationEngine().Process(
                exitSubLocationIntent, context, client),

            TakeIntent takeIntent => await new TakeOrDropInteractionProcessor(takeAndDropListParser,
                takeDropSelector).Process(takeIntent, context, client),

            DropIntent dropIntent => await new TakeOrDropInteractionProcessor(takeAndDropListParser,
                takeDropSelector).Process(dropIntent, context, client),

            SimpleIntent simpleInteraction => await RunSimple(simpleInteraction, turn),

            MultiNounIntent multiInteraction => await RunMultiNoun(multiInteraction, turn),

            // The parser produced an intent type this switch has no arm for. Nothing routes here
            // today; if it ever does, the turn log is what will say so.
            _ => (null, await NothingHappened(turn, TurnTerminalPath.UnmatchedIntentType))
        };

        if (result.resultObject is DisambiguationInteractionResult disambiguation)
            pendingQuestion.AskWhichOne(disambiguation);

        return result;
    }

    // The wrappers below exist so the dispatch switch above can record which branch ended the
    // turn (issue #578). A switch *expression* arm cannot assign, and classifying the intent
    // in a second switch beside the first would be a trap: adding an intent type to one and not the
    // other would silently mislabel every turn of that type.

    private async Task<(InteractionResult? resultObject, string ResultMessage)> RunSimple(
        SimpleIntent simpleInteraction, TurnState turn)
    {
        var engine = new SimpleInteractionEngine(itemProcessorFactory);
        var result = await engine.Process(simpleInteraction, host.Context, host.GenerationClient);
        turn.TerminalPath = engine.TerminalPath;
        return result;
    }

    private async Task<(InteractionResult? resultObject, string ResultMessage)> RunMultiNoun(
        MultiNounIntent multiInteraction, TurnState turn)
    {
        var engine = new MultiNounEngine();
        var result = await engine.Process(multiInteraction, host.Context, host.GenerationClient);
        turn.TerminalPath = engine.TerminalPath;
        return result;
    }

    /// <summary>The parser gave nothing usable, or a shape nothing handles: the narrator deflects.</summary>
    private async Task<string> NothingHappened(TurnState turn, TurnTerminalPath why)
    {
        turn.TerminalPath = why;
        return await NarratorDeflections.NothingHappened(turn.Command!, host.GenerationClient, host.Context);
    }
}
