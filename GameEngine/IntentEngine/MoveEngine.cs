using GameEngine.StaticCommand.Implementation;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Intent;
using Model.Interface;
using Model.Movement;

namespace GameEngine.IntentEngine;

public class MoveEngine : IIntentEngine
{
    internal virtual IRandomChooser Chooser => new RandomChooser();
    
    public async Task<(InteractionResult? resultObject, string ResultMessage)> Process(IntentBase intent, IContext context, IGenerationClient generationClient)
    {
        // TODO: Move from a dark location to another dark location and you die. 

        if (intent is not MoveIntent moveTo)
            throw new ArgumentException("Cast error");
        
        context.LastMovementDirection = moveTo.Direction;
        
        MovementParameters? movement = context.CurrentLocation.Navigate(moveTo.Direction, context);

        if (movement == null)
        {
            // "exit" and "leave" arrive as a move out. With no way out of the room, out of what the player is
            // sitting in is the only out there is (V-EXIT, zork1/gverbs.zil:632-636).
            if (moveTo.Direction == Direction.Out && SubLocations.ThePlayerIsIn(context) is { } seat)
                return (null, seat.GetOut(context));

            var boarded = await TryBoardTheNamedObject(moveTo, context, generationClient);
            if (boarded is not null)
                return boarded.Value;

            // No exit that way, but the player named something: the place an exit leads to or the door it goes
            // through ("leave through the bulkhead" arrives as out + bulkhead). The name says which way.
            if (await DestinationNavigation.TryNavigate(moveTo.Noun, context, generationClient) is { } named)
                return named;

            return (null, await GetGeneratedCantGoThatWayResponse(generationClient, moveTo.Direction.ToString(), context));
        }
        
        if (movement.WeightLimit < context.CarryingWeight)
            return (null, movement.WeightLimitFailureMessage);

        if (!movement.CanGo(context) || movement.Location == null)
            return (null, !string.IsNullOrEmpty(movement.CustomFailureMessage)
                ? movement.CustomFailureMessage + Environment.NewLine
                : await GetGeneratedCantGoThatWayResponse(generationClient, moveTo.Direction.ToString(), context));

        // Forget pronoun antecedents for items we left behind in the previous room, but keep them
        // for items the player is still carrying — "it" should still resolve to a carried
        // item after walking to the next room (issue #248).
        if (!context.HasMatchingNoun(context.LastNoun).HasItem)
            context.LastNoun = "";

        // A move made through a named object ("go through the window") makes that object "it", as in the
        // original, where IT is the last direct object. Resolved before moving, while it is in scope.
        var throughObject = string.IsNullOrWhiteSpace(moveTo.Noun)
            ? null
            : Repository.GetItemInScope(moveTo.Noun, context);

        var result = await Go(context, generationClient, movement);

        if (throughObject is not null)
            context.LastNoun = moveTo.Noun!;

        return (null, result);
    }

    /// <summary>
    ///     Issue #551. "enter &lt;thing&gt;" and "exit &lt;thing&gt;" are board/disembark commands, but the
    ///     AI parser's direction list also contains the words "enter" and "exit", so gpt-4o routinely
    ///     buckets bare "enter door" as a move in <see cref="Direction.In" /> - and "exit door" as one
    ///     in <see cref="Direction.Out" /> - with the door merely tagged as a noun. In the Planetfall
    ///     Elevator Lobby - a room with two doors and neither an In nor an Out exit - that meant a real
    ///     player got "You cannot go that way." where the #532 fix promises "Do you mean the lower or
    ///     the upper elevator door?". The deterministic TestParser maps both phrasings straight to
    ///     their sub-location intents, so the suite never saw either one.
    ///     <para>
    ///         Deliberately narrow, so this can only turn a refusal into the action the player asked for
    ///         and never redirect a move that already worked: it runs only after the map has said there
    ///         is NO exit this way at all, only for In and Out (the directions the words "enter" and
    ///         "exit" produce), and only when the noun they typed names something actually in scope.
    ///         Everything else - the "which door?" question, a sub-location to get into or out of, a
    ///         door to walk through, the plain refusal for a noun you can't enter - is
    ///         <see cref="EnterSubLocationEngine" />'s and <see cref="ExitSubLocationEngine" />'s
    ///         existing job, reached here exactly as the board/disembark intents reach it.
    ///     </para>
    /// </summary>
    private static async Task<(InteractionResult? resultObject, string ResultMessage)?> TryBoardTheNamedObject(
        MoveIntent moveTo, IContext context, IGenerationClient generationClient)
    {
        if (moveTo.Direction is not (Direction.In or Direction.Out) || string.IsNullOrWhiteSpace(moveTo.Noun))
            return null;

        if (Repository.GetItemInScope(moveTo.Noun, context) is null)
            return null;

        return moveTo.Direction == Direction.In
            ? await new EnterSubLocationEngine().Process(
                new EnterSubLocationIntent { Noun = moveTo.Noun, Message = moveTo.Message }, context, generationClient)
            : await new ExitSubLocationEngine().Process(
                new ExitSubLocationIntent { NounOne = moveTo.Noun, Message = moveTo.Message }, context,
                generationClient);
    }

    public static async Task<string> Go(IContext context, IGenerationClient generationClient, MovementParameters movement)
    {
        var previousLocation = context.CurrentLocation;
        context.CurrentLocation.OnLeaveLocation(context, movement.Location!, previousLocation);
        context.CurrentLocation = movement.Location!;

        var transitionMessage = movement.TransitionMessage ?? string.Empty;
        var beforeEnteringText = movement.Location!.BeforeEnterLocation(context, previousLocation);
        var processorText = LookProcessor.LookAround(context);
        var afterEnteringText = await movement.Location.AfterEnterLocation(context, previousLocation, generationClient);

        var result = transitionMessage + beforeEnteringText + processorText + afterEnteringText + Environment.NewLine;
        return result;
    }

    private async Task<string> GetGeneratedCantGoThatWayResponse(IGenerationClient generationClient, string direction,
        IContext context)
    {
        // If generation is disabled, always return standard response
        if (generationClient.IsDisabled)
            return "You cannot go that way. ";

        // 20% of the time, let's generate a response. Otherwise, give the standard response
        if (!Chooser.RollDiceSuccess(5))
            return "You cannot go that way. ";

        var request =
            new CannotGoThatWayRequest(context.CurrentLocation.GetDescriptionForGeneration(context), direction);
        var result = await generationClient.GenerateNarration(request, context.SystemPromptAddendum);
        return result;
    }
}