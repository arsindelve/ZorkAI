using GameEngine.StaticCommand.Implementation;

namespace GameEngine.Turn;

/// <summary>
///     "again" / "g": the previous command takes the place of what was typed, for every step after this one.
///     That includes rooms that answer raw text ("swim" at the Shore), which used to be handed the letter "g".
/// </summary>
internal sealed class AgainStep(ITurnHost host, AgainProcessor againProcessor) : ITurnStep
{
    public Task<TurnResult?> Run(TurnState turn)
    {
        var (command, nothingToRepeat) = againProcessor.Process(turn.Command!, host.Context);
        turn.Rewrite(command);

        return Task.FromResult(nothingToRepeat ? TurnResult.NotATurn(command) : null);
    }
}
