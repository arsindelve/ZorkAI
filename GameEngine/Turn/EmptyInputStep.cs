using GameEngine.IntentEngine;

namespace GameEngine.Turn;

/// <summary>Nothing typed. Does not count as a turn.</summary>
internal sealed class EmptyInputStep(ITurnHost host) : ITurnStep
{
    public async Task<TurnResult?> Run(TurnState turn) =>
        string.IsNullOrEmpty(turn.Command)
            ? TurnResult.NotATurn(await NarratorDeflections.NothingTyped(host.GenerationClient))
            : null;
}
