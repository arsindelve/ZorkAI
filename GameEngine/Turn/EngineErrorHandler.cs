using CloudWatch.Model;
using Microsoft.Extensions.Logging;
using Model.AIGeneration.Requests;

namespace GameEngine.Turn;

/// <summary>
///     Converts an unhandled turn-processing exception into a graceful, in-character narrator
///     "oops" response (issue #271). The exception is logged loudly — via the engine logger and,
///     best-effort, to CloudWatch with the turn correlation id — so the underlying bug is still
///     discoverable; the safety net must never <em>hide</em> a bug. The player gets a normal-shaped
///     200 turn response and can keep playing.
/// </summary>
internal sealed class EngineErrorHandler(
    ITurnHost host,
    PendingQuestion pendingQuestion,
    TurnRecorder recorder,
    Guid turnCorrelationId)
{
    /// <summary>
    ///     The static, last-resort response when a turn throws AND the narrator is unavailable (generation
    ///     disabled, or the AI client itself is what failed). Normally the player sees an AI-generated
    ///     variant instead.
    /// </summary>
    public const string FallbackMessage =
        "Something goes wrong, and for a moment the world seems to flicker. Perhaps try that a different way.";

    public async Task<string> Handle(Exception ex, TurnState turn, bool generationDisabled)
    {
        // Abandon any half-finished stateful interaction (disambiguation, save/quit confirmation,
        // "it" clarification). A crash can occur *after* the question was armed but before
        // the turn completed; if we leave it set, the NEXT turn's input is fed into that orphaned
        // processor instead of being parsed normally — soft-locking the player in a long-lived engine
        // (e.g. console runtime). Clearing it — and its persisted descriptors (issue #472), so the
        // orphaned prompt cannot be rehydrated on a later request either — keeps the "player can keep
        // playing" guarantee (issue #271).
        pendingQuestion.Clear();

        // Set before either log is written so both this turn's explicit error entry AND the ordinary
        // entry SafeRecord writes below agree on how the turn ended (issue #578). Whatever
        // branch was mid-flight when the exception was thrown never got to finish, so its own
        // classification would be a lie.
        turn.TerminalPath = TurnTerminalPath.EngineError;

        host.Logger?.LogError(ex,
            "Unhandled exception during turn processing for input '{Input}'. TurnCorrelationId: {TurnCorrelationId}",
            turn.Command, turnCorrelationId);

        // Best-effort structured log with the turn correlation id so the swallowed exception stays
        // discoverable. Logging must never be allowed to defeat the safety net it supports.
        try
        {
            recorder.RecordEngineError(turn, ex, turnCorrelationId);
        }
        catch (Exception loggingEx)
        {
            host.Logger?.LogError(loggingEx, "Failed to write engine-error turn log.");
        }

        // Prefer an AI-generated, in-character acknowledgement (consistent with the engine's other
        // deflection narration). Only fall back to the canned sentence when the narrator itself is
        // unavailable — i.e. generation is disabled, or the AI client is the very thing that failed.
        if (!generationDisabled)
        {
            try
            {
                var narration = await host.GenerationClient.GenerateNarration(
                    new EngineErrorRequest(), host.Context.SystemPromptAddendum);

                if (!string.IsNullOrWhiteSpace(narration))
                    return SafeRecord(turn, narration);
            }
            catch (Exception generationEx)
            {
                host.Logger?.LogError(generationEx,
                    "Engine-error narration generation itself failed; using static fallback.");
            }
        }

        return SafeRecord(turn, FallbackMessage);
    }

    /// <summary>
    ///     Records the turn as usual but, as the safety net's last line of defense, guarantees a non-empty
    ///     200 body even if recording itself throws.
    /// </summary>
    private string SafeRecord(TurnState turn, string message)
    {
        try
        {
            return recorder.Record(turn, message);
        }
        catch (Exception postEx)
        {
            host.Logger?.LogError(postEx, "Post-processing failed inside the engine-error safety net.");
            return message + Environment.NewLine;
        }
    }
}
