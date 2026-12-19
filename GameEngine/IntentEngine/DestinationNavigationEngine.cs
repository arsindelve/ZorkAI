using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Intent;
using Model.Interface;
using Model.Movement;

namespace GameEngine.IntentEngine;

/// <summary>
/// Handles <see cref="GoToDestinationIntent"/> (issue #268): "go to / walk to / head to ... a NAMED
/// room". Resolves the name against the current room's own exits and, for a single match, delegates
/// to <see cref="MoveEngine"/> so all gating (closed/locked doors, weight squeezes), leave/enter
/// hooks, and per-turn side-effects are reused unchanged. Two or more matches ask "which one?";
/// none gives a sensible refusal with no teleport.
/// </summary>
internal class DestinationNavigationEngine : IIntentEngine
{
    public async Task<(InteractionResult? resultObject, string ResultMessage)> Process(
        IntentBase intent, IContext context, IGenerationClient generationClient)
    {
        if (intent is not GoToDestinationIntent goTo)
            throw new ArgumentException("Cast error");

        // Checked before the fallback direction below: "go into the house" from the Kitchen arrives as
        // goto house + in, and must not walk anywhere.
        if (DestinationNavigation.AlreadyInside(goTo.Destination, context) is { } alreadyThere)
            return (null, alreadyThere);

        // gpt-5.4 (the parser model since gpt-4o retired) tags "go into the house" as a goto for
        // "house" plus the direction the player meant. From Behind House both "house" (the window
        // exit's DestinationAliases) and "window" (its GatingItem) now resolve on their own, but a name
        // that picks out no single neighbour still happens elsewhere - "house" is only a word of North
        // of House and South of House, so from West of House the goto alone asks "which one?". So when
        // the destination does not pick out exactly one neighbour and the tagged direction leads
        // somewhere, take the direction. A destination that does resolve always wins.
        if (goTo.FallbackDirection != Direction.Unknown
            && DestinationNavigation.ResolveAllAdjacent(goTo.Destination, context).Count != 1
            && context.CurrentLocation.Navigate(goTo.FallbackDirection, context) is not null)
            return await new MoveEngine().Process(
                new MoveIntent { Direction = goTo.FallbackDirection, Message = goTo.Message },
                context, generationClient);

        // Move (one match) or disambiguate (two+); null means no adjacent room matched, so we give the
        // "go to"-flavoured refusal.
        var navigated = await DestinationNavigation.TryNavigate(goTo.Destination, context, generationClient);
        if (navigated is not null)
            return navigated.Value;

        return (null, await CantGetThere(generationClient, context, goTo.Destination));
    }

    private static async Task<string> CantGetThere(
        IGenerationClient client, IContext context, string destination)
    {
        if (client.IsDisabled)
            return "You can't get there from here. ";

        var request = new CannotReachLocationRequest(
            context.CurrentLocation.GetDescriptionForGeneration(context), destination);
        return await client.GenerateNarration(request, context.SystemPromptAddendum);
    }
}
