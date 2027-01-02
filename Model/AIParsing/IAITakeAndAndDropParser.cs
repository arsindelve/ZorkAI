namespace Model.AIParsing;

/// <summary>
/// Picks, from a list of objects, the ones a take or drop command means. The list has one object to a line, each
/// starting with the object's own name; the answer is those names, and the player's own word for anything the
/// command asks for that is not in the list.
/// </summary>
public interface IAITakeAndAndDropParser
{
    /// <param name="input">The player's command.</param>
    /// <param name="objectsInReach">The objects the player could take, one to a line.</param>
    Task<string[]> GetListOfItemsToTake(string input, string objectsInReach);

    /// <param name="input">The player's command.</param>
    /// <param name="objectsHeld">The objects the player is holding, one to a line.</param>
    Task<string[]> GetListOfItemsToDrop(string input, string objectsHeld);
}
