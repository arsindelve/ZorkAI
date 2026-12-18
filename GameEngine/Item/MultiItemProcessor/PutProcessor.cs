using GameEngine.Item.ItemProcessor;
using Model.Interface;
using Model.Item;

namespace GameEngine.Item.MultiItemProcessor;

public class PutProcessor : IMultiNounVerbProcessor
{
    public InteractionResult? Process(MultiNounIntent action, IContext context, IInteractionTarget itemOne,
        IInteractionTarget itemTwo)
    {
        if (itemOne is not IItem castItemOne)
            throw new Exception("Cast Error");

        // If the receiver (item two) is not an item that can hold
        // other items, this interaction is never going to work
        if (itemTwo is not ICanContainItems itemReceiver)
            return null;

        switch (action.Verb.ToLowerInvariant().Trim())
        {
            case "put":
            case "jam":
            case "place":
            case "shove":
            case "push":
            // DROP X IN/ON Y is a put in the original (zork1/gsyntax.zil:182-184, V-PUT / V-PUT-ON). The
            // deterministic parser hands it over with the verb as typed, so without this "drop the sword
            // in the case" reached no handler and the sword stayed in hand.
            case "drop":

                switch (action.Preposition.ToLowerInvariant().Trim())
                {
                    case "onto":
                    case "on":
                    case "in":
                    case "into":
                    case "inside":

                        return PutTheThingIntoTheThing(castItemOne, itemReceiver, context);

                    default:
                        return null;
                }
        }

        return null;
    }

    private static InteractionResult PutTheThingIntoTheThing(IItem item, ICanContainItems itemReceiver,
        IContext context)
    {
        if (item.CurrentLocation is not IContext)
            return new PositiveInteractionResult($"You don't have the {item.NounsForMatching.First()}. ");

        // See if the container has a sub-component that will actually take the item. Example would
        // be a pocket in a uniform. The pocket should get the item, not the uniform. 
        itemReceiver = itemReceiver.ForwardingContainer ?? itemReceiver;

        if (itemReceiver == item)
            return new PositiveInteractionResult("You can't put something in itself. ");

        // Is the recipient open?
        if (itemReceiver is IOpenAndClose { IsOpen: false })
            return new PositiveInteractionResult("It's closed. ");

        // Issue #417: type before room. HaveRoomForItem is size-based, so a container with a small
        // SpaceForItems (the spool reader has 1) rejects any oversized item even when it is empty -
        // and its NoRoomMessage can then assert an occupancy that isn't true ("There's already a
        // spool in the reader."). An item the container can never hold deserves the type refusal
        // whatever its size; NoRoomMessage is reserved for items that really are the right type.
        if (itemReceiver.CanOnlyHoldTheseTypes.Any() &&
            !itemReceiver.CanOnlyHoldTheseTypes.Any(allowedType => allowedType.IsInstanceOfType(item)))
        {
            string? itemMismatchError = itemReceiver.CanOnlyHoldTheseTypesErrorMessage(item.Name);
            if (!string.IsNullOrEmpty(itemMismatchError))
                return new PositiveInteractionResult(itemMismatchError);

            return new NoNounMatchInteractionResult();
        }

        if (!itemReceiver.HaveRoomForItem(item))
            return new PositiveInteractionResult(itemReceiver.NoRoomMessage);

        item.CurrentLocation?.RemoveItem(item);
        item.CurrentLocation = itemReceiver;

        itemReceiver.ItemPlacedHere(item);
        itemReceiver.OnItemPlacedHere(item, context);

        return new PositiveInteractionResult(itemReceiver.ItemPlacedHereResult(item, context));
    }
}