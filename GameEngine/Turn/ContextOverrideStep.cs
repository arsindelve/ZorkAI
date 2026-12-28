namespace GameEngine.Turn;

/// <summary>
///     Lets a game's context fully handle the raw command before normal parsing. Zork's spirit (dead) state uses
///     it to answer most verbs with canned ghost responses while letting movement and resurrection fall through
///     by returning null (issue #17). Does not count as a turn.
/// </summary>
internal sealed class ContextOverrideStep(ITurnHost host) : ITurnStep
{
    public Task<TurnResult?> Run(TurnState turn)
    {
        var contextOverride = host.Context.InterceptPlayerCommand(turn.Command);
        return Task.FromResult(contextOverride is null ? null : TurnResult.NotATurn(contextOverride));
    }
}
