using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Intent;
using Model.Interface;
using Model.Location;
using Model.Movement;

namespace GameEngine.IntentEngine;

internal class ExitSubLocationEngine : IIntentEngine
{
    public async Task<(InteractionResult? resultObject, string ResultMessage)> Process(IntentBase intent, IContext context, IGenerationClient generationClient)
    {
        if (intent is not ExitSubLocationIntent exit)
            throw new ArgumentException("Cast error");

        // Nothing named: "get out", "stand up". The player leaves whatever they are in, and walks out if they are
        // in nothing (V-DISEMBARK and V-EXIT, zork1/gverbs.zil:418-422, 632-641).
        if (string.IsNullOrWhiteSpace(exit.NounOne))
            return SubLocations.ThePlayerIsIn(context) is { } seat
                ? (null, seat.GetOut(context))
                : await new MoveEngine().Process(new MoveIntent { Direction = Direction.Out, Message = exit.Message },
                    context, generationClient);

        // Model 2: CurrentLocation IS the sub-location (e.g., Planetfall BedLocation)
        // Check this first because the item might not be in scope from the sub-location
        if (context.CurrentLocation is ISubLocation currentAsSubLocation)
            return (null, currentAsSubLocation.GetOut(context));

        // Symmetric to EnterSubLocationEngine: resolve only once the noun names one thing (issue #532).
        var ambiguous = NounDisambiguator.Check(exit.NounOne, context, "exit {0}");
        if (ambiguous is not null)
            return (ambiguous, ambiguous.InteractionMessage);

        var subLocation = Repository.GetItemInScope(exit.NounOne, context);
        // Sometimes the name of the sub-location gets stuffed into the second noun. Stupid parser
        if (subLocation == null && !string.IsNullOrEmpty(exit.NounTwo))
            subLocation = Repository.GetItemInScope(exit.NounTwo, context);

        if (subLocation == null)
        {
            // As on the way in (EnterSubLocationEngine): a name that is nothing here may be a way out of the room,
            // the place an exit leads to or the door it goes through.
            return await DestinationNavigation.TryNavigate(exit.NounOne, context, generationClient)
                   ?? (null, await GetGeneratedCantGoThatWayResponse(generationClient, context, exit.NounOne));
        }

        if (subLocation is not ISubLocation subLocationInstance)
        {
            // Symmetric to EnterSubLocationEngine (issue #262): "exit <door>" means "go through it",
            // so "exit window" from the Kitchen leaves the same way "enter window" from Behind House
            // arrives. From a given room a door gates one passage, so enter/exit traverse it
            // identically - the map says which way. See DoorReroute.
            var reroute = await DoorReroute.TryTraverse(subLocation, context, generationClient);
            if (reroute is not null)
                return reroute.Value;

            // Not a door - you simply can't exit it. Say so plainly (matches the enter side, #262).
            return (null, "You can't exit that. ");
        }

        // Model 1: Parent location with SubLocation property set (e.g., ZorkOne boat)
        if (context.CurrentLocation.SubLocation == subLocationInstance)
            return (null, subLocationInstance.GetOut(context));

        return (null, $"You're not in the {exit.NounOne}. ");
    }

    private async Task<string> GetGeneratedCantGoThatWayResponse(IGenerationClient generationClient, IContext context,
        string noun)
    {
        // If generation is disabled, return standard response
        if (generationClient.IsDisabled)
            return "You cannot go that way. ";

        var request = new CannotExitSubLocationRequest(context.CurrentLocation.GetDescriptionForGeneration(context), noun);
        var result = await generationClient.GenerateNarration(request, context.SystemPromptAddendum);
        return result;
    }
}