using Model.Interface;
using Model.Item;
using Model.Location;

namespace GameEngine.IntentEngine;

/// <summary>
///     The things a player gets into: the boat, a bunk, the pod's webbing. A game keeps the player in one in either
///     of two ways, and everything that asks "is the player in something?" asks here.
/// </summary>
internal static class SubLocations
{
    /// <summary>
    ///     What the player is in, if anything: the room itself when the room is the inside of something (the bunk),
    ///     otherwise what the room says the player is sitting in (the boat).
    /// </summary>
    public static ISubLocation? ThePlayerIsIn(IContext context) =>
        context.CurrentLocation as ISubLocation ?? context.CurrentLocation.SubLocation;

    /// <summary>The thing here that can be boarded, when there is exactly one.</summary>
    public static IItem? TheOnlyOneHere(IContext context)
    {
        var here = (context.CurrentLocation as ICanContainItems)?.GetAllItemsRecursively ?? [];
        var boardable = here.Concat(context.GetAllItemsRecursively ?? [])
            .Where(item => item is ISubLocation && Repository.IsItemAccessible(item, context))
            .Distinct().ToList();
        return boardable.Count == 1 ? boardable[0] : null;
    }
}
