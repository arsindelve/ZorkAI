namespace GameEngine.Turn;

/// <summary>
///     Notes which room the turn starts in, so the client can tell afterwards whether the player moved. It sits
///     after the pending-question and empty-input steps on purpose: those turns leave the note as it was.
/// </summary>
internal sealed class StartingRoomStep(ITurnHost host) : ITurnStep
{
    public Task<TurnResult?> Run(TurnState turn)
    {
        host.Context.PreviousLocationName = host.Context.CurrentLocation.Name;
        return Task.FromResult<TurnResult?>(null);
    }
}
