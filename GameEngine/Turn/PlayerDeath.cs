namespace GameEngine.Turn;

internal static class PlayerDeath
{
    /// <summary>
    ///     When the context reports the player died before their command ran (hunger, say): restarts the game and
    ///     ends the turn with the death message and the room they wake in. Null when nobody died.
    /// </summary>
    public static TurnResult? BeforeTheCommand(ITurnHost host)
    {
        if (host.Context.PendingDeath is not { } death)
            return null;

        var deathMessage = death.InteractionMessage;
        host.RestartAfterDeath(death.DeathCount);
        return TurnResult.NotATurn(deathMessage + host.Context.CurrentLocation.GetDescription(host.Context));
    }
}
