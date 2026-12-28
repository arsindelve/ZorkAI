namespace GameEngine.Turn;

/// <summary>
///     A question the game is waiting on (save name, quit, "which one?", "what item?") gets the input before
///     anything reads it as a command. Its reply does not count as a turn. When the answer completes a command
///     ("the rusty one" completing "drop knife"), that command carries on through the rest of the steps.
/// </summary>
internal sealed class PendingQuestionStep(PendingQuestion pendingQuestion) : ITurnStep
{
    public async Task<TurnResult?> Run(TurnState turn)
    {
        if (!pendingQuestion.IsWaiting)
            return null;

        var answer = await pendingQuestion.Give(turn.Command);

        if (answer.Finished)
            turn.Rewrite(answer.Output);

        return answer.RunOutputAsCommand ? null : TurnResult.NotATurn(answer.Output);
    }
}
