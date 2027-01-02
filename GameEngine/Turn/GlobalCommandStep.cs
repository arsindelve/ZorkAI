using GameEngine.IntentEngine;

namespace GameEngine.Turn;

/// <summary>
///     Global commands work always, everywhere: look, inventory, wait and the compass directions. They count as
///     a turn, except the free ones (<see cref="TurnState.IsFreeCommand" />), and actors act afterwards either
///     way. The match itself was made in <see cref="BeginTurnStep" />; a room's raw-input answer comes first.
/// </summary>
internal sealed class GlobalCommandStep(ITurnHost host, GlobalCommandRunner globalCommands) : ITurnStep
{
    public async Task<TurnResult?> Run(TurnState turn)
    {
        var intent = turn.EarlyGlobalIntent;
        if (intent is null)
            return null;

        turn.ParsedIntent = IntentShapeDescriber.Describe(intent);

        var resultMessage = intent switch
        {
            GlobalCommandIntent global => await globalCommands.Run(global, turn.Command),
            MoveIntent moveInteraction => (await new MoveEngine().Process(moveInteraction, host.Context,
                host.GenerationClient)).ResultMessage,
            _ => null
        };

        return TurnResult.Turn(resultMessage, turn.IsFreeCommand);
    }
}
