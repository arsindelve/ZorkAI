namespace GameEngine.Turn;

/// <summary>
///     System, or "meta" commands: save, restore, quit, verbose and the like. They do not count as a turn, and
///     they come before everything a game or a room can do with the input, so they always work: in a room that
///     answers every command, and for a dead player.
/// </summary>
internal sealed class SystemCommandStep(ITurnHost host, GlobalCommandRunner globalCommands) : ITurnStep
{
    public async Task<TurnResult?> Run(TurnState turn)
    {
        if (host.Parser.DetermineSystemIntentType(turn.Command) is not GlobalCommandIntent global)
            return null;

        turn.ParsedIntent = IntentShapeDescriber.Describe(global);
        return TurnResult.NotATurn(await globalCommands.Run(global, turn.Command));
    }
}
