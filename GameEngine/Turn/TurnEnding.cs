using Microsoft.Extensions.Logging;

namespace GameEngine.Turn;

/// <summary>
///     Finishes a turn once a step has answered. A reply that is not a turn is just recorded. A real turn lets
///     the actors act and the context close the turn, and handles the player dying along the way.
/// </summary>
internal sealed class TurnEnding(ITurnHost host, PendingQuestion pendingQuestion, TurnRecorder recorder)
{
    public async Task<string> Finish(TurnState turn, TurnResult result) =>
        result.CountsAsTurn
            ? await ActorsThenEndOfTurn(turn, result.Message, result.SkipSurvivalClock)
            : recorder.Record(turn, result.Message!);

    private async Task<string> ActorsThenEndOfTurn(TurnState turn, string? turnResult, bool isFreeCommand)
    {
        var contextPrepend = turn.ContextPrepend;

        // The player died during the turn (e.g., from location hazards, items, etc.). Include any context
        // and turn result before the death message (e.g., "The door opens."). The death message is already
        // in turnResult since it was returned from the interaction.
        if (host.Context.PendingDeath is not null)
            return DeathAfter(turn, FormatResult(contextPrepend, turnResult, null, null));

        // Skip actor processing when disambiguation question is being asked
        // The player hasn't completed a real action yet - just asking for clarification
        // Note: When disambiguation is resolved (player answers), the clarified command IS a real action
        var actors = pendingQuestion.IsWhichOne
            ? string.Empty
            : await ProcessActors();

        // The player died during actor processing (e.g., Bio Lock mutations). The death message is already
        // included in the actors' output (from BioLockStateMachineManager etc.).
        if (host.Context.PendingDeath is not null)
            return DeathAfter(turn, FormatResult(contextPrepend, turnResult, actors, null));

        // Free commands (issue #354) skip end-of-turn survival-clock processing (e.g. Planetfall's
        // Chronometer tick) - actors above still ran, so the world keeps moving, but the player's own
        // status check doesn't itself consume survival-clock time.
        var contextAppend = isFreeCommand ? null : host.Context.ProcessEndOfTurn();
        return recorder.Record(turn, FormatResult(contextPrepend, turnResult, actors, contextAppend));
    }

    /// <summary>Everything said before the death, then the game restarts and the new room is described.</summary>
    private string DeathAfter(TurnState turn, string preDeathOutput)
    {
        host.RestartAfterDeath(host.Context.PendingDeath!.DeathCount);
        return recorder.Record(turn,
            preDeathOutput + "\n" + host.Context.CurrentLocation.GetDescription(host.Context));
    }

    private async Task<string> ProcessActors()
    {
        var actorResults = string.Empty;
        foreach (var actor in host.Context.Actors.ToList())
        {
            host.Logger?.LogDebug($"Processing actor: {actor.GetType()}");
            var task = await actor.Act(host.Context, host.GenerationClient);
            actorResults += $"{task} ";

            // Stop processing actors if death occurred - subsequent actors should not run
            if (host.Context.PendingDeath is not null)
            {
                host.Logger?.LogDebug("Death occurred during actor processing, stopping remaining actors");
                break;
            }
        }

        return actorResults.Trim();
    }

    private static string FormatResult(string? contextPrepend, string? mainBody, string? actorResult,
        string? contextAppend)
    {
        var sb = new StringBuilder();

        if (!string.IsNullOrEmpty(contextPrepend))
            sb.AppendLine(contextPrepend.TrimEnd());

        if (!string.IsNullOrEmpty(mainBody))
            sb.AppendLine(mainBody.TrimEnd());

        if (!string.IsNullOrEmpty(actorResult))
            sb.AppendLine("\n" + actorResult.TrimEnd());

        if (!string.IsNullOrEmpty(contextAppend))
            sb.AppendLine("\n" + contextAppend.TrimEnd());

        return sb.ToString();
    }
}
