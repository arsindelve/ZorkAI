using GameEngine.Item;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Intent;
using Model.Interface;
using Model.Item;
using Model.Location;
using Model.Movement;

namespace GameEngine.IntentEngine;

internal class EnterSubLocationEngine : IIntentEngine
{
    public async Task<(InteractionResult? resultObject, string ResultMessage)> Process(IntentBase intent, IContext context, IGenerationClient generationClient)
    {
        if (intent is not EnterSubLocationIntent enter)
            throw new ArgumentException("Cast error");

        // Nothing named: "get in", "hop in". The one thing here that can be boarded is meant, as the
        // original's syntaxes find it for themselves; with none, or several, the player walks in.
        if (string.IsNullOrWhiteSpace(enter.Noun))
        {
            if (SubLocations.TheOnlyOneHere(context) is not { } onlyOne)
                return await new MoveEngine().Process(new MoveIntent { Direction = Direction.In, Message = enter.Message },
                    context, generationClient);

            enter = enter with { Noun = OwnName.NounFor(onlyOne) };
        }

        // Ask before resolving. GetItemInScope returns the FIRST match, so without this a room with two
        // doors silently picked one for "enter door" while answering "Do you mean...?" to "examine door"
        // (issue #532). The player gets the same question either way now.
        var ambiguous = NounDisambiguator.Check(enter.Noun, context, "enter {0}");
        if (ambiguous is not null)
            return (ambiguous, ambiguous.InteractionMessage);

        IItem? subLocation = Repository.GetItemInScope(enter.Noun, context);

        // The thing entered becomes "it" (the original's IT is the last direct object), so "close it"
        // after "enter boat" or "enter window" means that object, not whatever was handled before.
        if (subLocation is not null)
            context.LastNoun = enter.Noun;

        if (subLocation == null)
        {
            // Issue #268: "enter <room>" — when the noun isn't an item in scope, it may be the NAME of
            // an adjacent room ("enter the kitchen", "enter elevator"). Share the move/disambiguate flow
            // with "go to <room>"; a null result means no adjacent room matched, so we fall back to the
            // "enter"-flavoured refusal.
            return await DestinationNavigation.TryNavigate(enter.Noun, context, generationClient)
                   ?? (null, await GetGeneratedCantGoThatWayResponse(generationClient, context, enter.Noun));
        }

        if (subLocation is not ISubLocation subLocationInstance)
        {
            // The noun resolved to a real, in-scope item that isn't a sub-location (issue #262). If
            // it's the door gating one of this room's exits, "enter <door>" means "go through it" -
            // so the bare noun "pod" behaves like the full phrase "escape pod" (a Move), instead of a
            // generic refusal the narrator dresses up as a mock. See DoorReroute.
            var reroute = await DoorReroute.TryTraverse(subLocation, context, generationClient);
            if (reroute is not null)
                return reroute.Value;

            // Not a door - you simply can't enter it. Say so plainly rather than mocking a valid noun.
            return (null, "You can't enter that. ");
        }

        if (context.CurrentLocation.SubLocation == subLocationInstance)
            return (null, $"You're already in the {enter.Noun}. ");

        // A vehicle in the player's hands has to be put down first (PRE-BOARD, zork1/gverbs.zil:208-211).
        if (context.Items.Contains(subLocation))
            return (null, $"The {enter.Noun} must be on the ground to be boarded. ");

        return (null, subLocationInstance.GetIn(context));
    }

    private static async Task<string> GetGeneratedCantGoThatWayResponse(IGenerationClient generationClient,
        IContext context, string noun)
    {
        // If generation is disabled, return standard response
        if (generationClient.IsDisabled)
            return "You cannot go that way. ";

        var request = new CannotEnterSubLocationRequest(context.CurrentLocation.GetDescriptionForGeneration(context), noun);
        var result = await generationClient.GenerateNarration(request, context.SystemPromptAddendum);
        return result;
    }
}