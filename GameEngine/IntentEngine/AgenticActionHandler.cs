using System.Diagnostics;
using System.Text.RegularExpressions;
using GameEngine.Item.ItemProcessor;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.AIParsing;
using Model.Interface;
using Model.Item;
using Model.Location;

namespace GameEngine.IntentEngine;

/// <summary>
///     What the agentic narrator's turn came to. <see cref="StateChanged" /> is false for a pure
///     deflection (narration only, or every tool refused) - the engines then record their own
///     no-handler <c>TurnTerminalPath</c> rather than <c>Handled</c> (issue #578).
/// </summary>
internal sealed record AgenticOutcome(InteractionResult? ResultObject, string ResultMessage, bool StateChanged);

/// <summary>
///     Issue #136: the shared "narrator with hands" fall-through. When a command matched no game
///     mechanic and the acted-upon noun is an item the player is CARRYING, the engines consult the
///     <see cref="IAgenticActionParser" /> seam, which may narrate the outcome and emit DROP/DESTROY
///     tool calls that make the world state match the narration. Anything the game models upstream is
///     intercepted before the fall-through narrators, so by construction there is zero overlap with
///     real mechanics.
/// </summary>
internal static class AgenticActionHandler
{
    /// <summary>
    ///     Consults the agentic narrator for an unhandled action, applying whatever tool calls come
    ///     back. Returns null whenever the caller should keep its existing narration-only behavior:
    ///     the seam is unavailable or generation is disabled, the trigger gate fails (the noun does not
    ///     precisely name a held item - checked BEFORE any AI call), the seam failed or returned nothing,
    ///     or every tool it asked for was unusable.
    /// </summary>
    /// <param name="playerInput">The player's raw input, passed verbatim to the narrator.</param>
    /// <param name="targetNoun">The acted-upon noun; must precisely name an item in inventory (the gate).</param>
    /// <param name="context">The game context.</param>
    /// <param name="itemProcessorFactory">Carries the seam; null-safe for engines built without one.</param>
    /// <param name="generationClient">
    ///     The narrator client: its kill switch, recent turns, generated flag and leak recording all
    ///     apply to agentic narration exactly as they do to ordinary narration.
    /// </param>
    /// <param name="noToolResultObject">
    ///     The result object to surface when nothing changed - the caller's existing no-effect result,
    ///     so an all-talk reply keeps today's "nothing happened" semantics.
    /// </param>
    internal static async Task<AgenticOutcome?> TryResolveAgenticAction(
        string? playerInput,
        string? targetNoun,
        IContext context,
        IItemProcessorFactory? itemProcessorFactory,
        IGenerationClient generationClient,
        InteractionResult? noToolResultObject)
    {
        var parser = itemProcessorFactory?.AgenticActionParser;
        if (parser is null || string.IsNullOrWhiteSpace(playerInput) || string.IsNullOrWhiteSpace(targetNoun))
            return null;

        // NoGeneratedResponses sets IsDisabled: the game must stay deterministic, so the AI narrator
        // must neither speak nor - worse - change the world. Same kill switch ConversationHandler honors.
        if (generationClient.IsDisabled)
            return null;

        // The trigger gate, deliberately checked before the (expensive) AI call: the acted-upon noun
        // must PRECISELY name an item in the player's top-level inventory. GetItemInInventory matches by
        // loose containment, so on its own "tear up the kitchen card" would reach the held ID card through
        // its bare "card" (issue #536); the precise-name check refuses that coincidence. Top-level matches
        // DropIt's own reach, so the narration can never claim to dispose of something the drop
        // mechanic would refuse to touch.
        var gateItem = Repository.GetItemInInventory(targetNoun, context);
        if (gateItem is null || !context.Items.Contains(gateItem) || !NounMatch.PreciselyNames(gateItem, targetNoun))
            return null;

        var request = new AgenticActionRequest(
            playerInput,
            context.ItemListDescription(string.Empty, null),
            context.CurrentLocation.GetDescriptionForGeneration(context),
            context.SystemPromptAddendum,
            (generationClient.LastFiveInputOutputs ?? []).Select(t => (t.Item1, t.Item2, t.Item3)).ToList());

        AgenticActionResult? result;
        try
        {
            result = await parser.Resolve(request);
        }
        catch (Exception ex)
        {
            // The seam is an optional enhancement, and the unavailable-seam contract
            // (IItemProcessorFactory.AgenticActionParser) promises narration-only degradation. A
            // parser that throws (an OpenAI timeout or outage) must degrade the same way - never
            // abort the whole turn into the issue-#271 engine-error response. Trace, not Debug:
            // Debug.WriteLine is compiled out of Release builds and would hide the failure.
            Trace.TraceError($"Agentic narrator failed; keeping the narration-only fall-through. {ex}");
            result = null;
        }

        // Defensive: an absent reply means the narrator has nothing to add - keep today's behavior.
        if (result is null)
            return null;

        if (result.ToolCalls is not { Count: > 0 })
        {
            // The narrator was not certain the action is plausible and grounded: no state change,
            // just its deflection. Empty narration (the inert test default) falls through entirely.
            return string.IsNullOrWhiteSpace(result.Narration)
                ? null
                : Narrated(generationClient, playerInput,
                    new AgenticOutcome(noToolResultObject, result.Narration + Environment.NewLine, false));
        }

        List<ToolOutcome> outcomes = [];

        foreach (var toolCall in result.ToolCalls)
        {
            var item = ResolveTarget(toolCall.TargetNoun, gateItem, playerInput, context);
            if (item is null)
            {
                // Not something the player named and holds: ignored, but never silently - the
                // narration may describe it, so the reply has to say it didn't happen.
                outcomes.Add(new ToolOutcome(toolCall.TargetNoun, "You don't have that!", false, false));
                continue;
            }

            var label = item.NounsForMatching.FirstOrDefault() ?? toolCall.TargetNoun;

            switch (toolCall.Tool)
            {
                case AgenticTool.Drop:
                    // Reuse the real drop mechanic so the worn-clothing and IDropSpecialLocation
                    // guards still apply; the AI narration replaces its plain "Dropped" message.
                    var specialLocation = context.CurrentLocation is IDropSpecialLocation;
                    var dropResult = TakeOrDropInteractionProcessor.DropIt(context, item);
                    var dropped = !context.Items.Contains(item);

                    // A special drop location (the chasm, a treetop) rewrites the outcome: its message
                    // is the truth, and the AI narration was written blind to it.
                    outcomes.Add(new ToolOutcome(label,
                        dropped && !specialLocation ? "Dropped." : dropResult.InteractionMessage,
                        dropped, dropped && specialLocation));
                    break;

                case AgenticTool.Destroy:
                    // Mirror DropIt's worn-clothing guard: vaporizing something still being worn
                    // would leave BeingWorn set on a destroyed instance.
                    if (item is IAmClothing { BeingWorn: true })
                    {
                        outcomes.Add(new ToolOutcome(label, TakeOrDropInteractionProcessor.TakeItOffFirstMessage,
                            false, false));
                        break;
                    }

                    // Destroying a container would silently take its contents with it (the sack's
                    // garlic, the uniform pocket's ID card); refuse until it is empty.
                    if (item is ICanContainItems { Items.Count: > 0 })
                    {
                        outcomes.Add(new ToolOutcome(label, $"You'll have to empty the {label} first. ", false,
                            false));
                        break;
                    }

                    // A destroyed item must stop acting: lit candles, a lantern or a burning match keep
                    // a per-turn timer that would otherwise go on narrating an object that is gone.
                    if (item is ITurnBasedActor actor)
                        context.RemoveActor(actor);

                    Repository.DestroyItem(item);
                    outcomes.Add(new ToolOutcome(label, "Destroyed.", true, false));
                    break;
            }
        }

        // Every tool was refused or ignored: surfacing the AI narration would describe a state
        // change that never happened, so surface the guards' own refusals (or fall through).
        if (!outcomes.Any(o => o.Applied))
        {
            var refusals = outcomes.Where(o => o.Message != "You don't have that!").ToList();
            return refusals.Count == 0
                ? null
                : Narrated(generationClient, playerInput,
                    new AgenticOutcome(noToolResultObject, Describe(refusals) + Environment.NewLine, false));
        }

        // The AI narration is trusted only when every tool it asked for really happened as an ordinary
        // drop/destroy. Otherwise (a refusal, an ignored target, a special drop location rewriting the
        // outcome) it describes things that did not happen, so the reply lists what actually did, item
        // by item, in the classic "leaflet: Dropped." style.
        var narration = outcomes.All(o => o.Applied && !o.Special)
            ? string.IsNullOrWhiteSpace(result.Narration) ? "Done. " : result.Narration
            : Describe(outcomes);

        return Narrated(generationClient, playerInput,
            new AgenticOutcome(new PositiveInteractionResult(narration), narration + Environment.NewLine, true));
    }

    /// <summary>
    ///     A tool target is honored only for an item the player actually named: the gate item (which
    ///     the player's own noun precisely named), when the narrator's target could name it; or another
    ///     top-level held item the narrator's target precisely names AND the player's input mentions.
    ///     Re-resolving the bare target through the loose GetItemInInventory would let "knife" land on
    ///     whichever knife came first (issue #536's trap), or act on an item the player never mentioned.
    /// </summary>
    private static IItem? ResolveTarget(string? target, IItem gateItem, string playerInput, IContext context)
    {
        if (string.IsNullOrWhiteSpace(target))
            return null;

        // Still held, too: a second tool aimed at an item an earlier tool already disposed of
        // ("leaflet" then its synonym "pamphlet") must not report a second disposal.
        if (NounMatch.CouldName(gateItem, target))
            return context.Items.Contains(gateItem) ? gateItem : null;

        var named = context.Items
            .Where(item => NounMatch.PreciselyNames(item, target))
            .ToList();

        if (named.Count != 1)
            return null;

        return Regex.IsMatch(playerInput, $@"\b{Regex.Escape(target.Trim())}\b", RegexOptions.IgnoreCase)
            ? named[0]
            : null;
    }

    private static string Describe(IReadOnlyList<ToolOutcome> outcomes)
    {
        // One item: its own message says it all. Several: name each one.
        if (outcomes.Count == 1)
            return outcomes[0].Message.Trim() + " ";

        return string.Join(Environment.NewLine, outcomes.Select(o => $"{o.Label}: {o.Message.Trim()}")) + " ";
    }

    /// <summary>
    ///     Agentic narration is narrator fall-through like any other: flag the turn as generated and let
    ///     leak recording see it.
    /// </summary>
    private static AgenticOutcome Narrated(IGenerationClient generationClient, string playerInput,
        AgenticOutcome outcome)
    {
        generationClient.OnGenerate?.Invoke();
        generationClient.RecordExternalNarration(new AgenticActionNarrationRequest(playerInput));
        return outcome;
    }

    private sealed record ToolOutcome(string Label, string Message, bool Applied, bool Special);
}
