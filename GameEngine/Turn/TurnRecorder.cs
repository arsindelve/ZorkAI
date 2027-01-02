using CloudWatch;
using CloudWatch.Model;
using Microsoft.Extensions.Logging;

namespace GameEngine.Turn;

/// <summary>
///     Writes down what a turn was: the turn log, the short history the narrator is given, and the last
///     response, which the next turn's pronouns read.
/// </summary>
internal sealed class TurnRecorder(ITurnHost host)
{
    /// <summary>Five turns, like the narrator prompt says; this list is saved with every web session.</summary>
    private const int MaxRecentTurns = 5;

    private bool _lastResponseWasGenerated;

    /// <summary>Set once the engine is initialized; null means no turn log is written.</summary>
    public ICloudWatchLogger<TurnLog>? TurnLogger { get; set; }

    /// <summary>The narrator wrote something this turn, so the history marks the response as generated.</summary>
    public void NoteGeneratedResponse() => _lastResponseWasGenerated = true;

    /// <summary>Records the finished turn and returns the text to send to the player.</summary>
    public string Record(TurnState turn, string finalResult)
    {
        var context = host.Context;

        host.Logger?.LogDebug($"Items in inventory: {context.LogItems()}");
        host.Logger?.LogDebug($"Items in location: {context.CurrentLocation.LogItems()}");
        host.Logger?.LogDebug($"Moves: {context.Moves}");

        if (!string.IsNullOrEmpty(turn.Command))
            TurnLogger?.WriteLogEvents(new TurnLog
            {
                SessionId = context.TurnLogSessionId,
                Location = context.CurrentLocation.Name,
                Score = context.Score,
                Moves = context.Moves,
                Input = turn.Command,
                Response = finalResult.Trim(),
                ParsedIntent = turn.ParsedIntent,
                TerminalPath = turn.TerminalPath
            });

        if (!string.IsNullOrEmpty(finalResult))
        {
            context.RecentTurns.Add((turn.Command!, finalResult, _lastResponseWasGenerated));
            if (context.RecentTurns.Count > MaxRecentTurns)
                context.RecentTurns.RemoveRange(0, context.RecentTurns.Count - MaxRecentTurns);
            host.GenerationClient.LastFiveInputOutputs = context.RecentTurns.ToList();
        }

        _lastResponseWasGenerated = false;

        // Store response for pronoun resolution
        var trimmedResult = finalResult.TrimEnd();
        if (!string.IsNullOrWhiteSpace(trimmedResult))
            context.LastResponse = trimmedResult;

        return trimmedResult + Environment.NewLine;
    }

    /// <summary>The turn log entry for a turn that threw. The caller guards against this throwing too.</summary>
    public void RecordEngineError(TurnState turn, Exception ex, Guid turnCorrelationId)
    {
        var context = host.Context;
        TurnLogger?.WriteLogEvents(new TurnLog
        {
            SessionId = context.TurnLogSessionId,
            Location = context.CurrentLocation.Name,
            Score = context.Score,
            Moves = context.Moves,
            Input = turn.Command ?? string.Empty,
            Response = $"ENGINE ERROR ({turnCorrelationId}): {ex}",
            ParsedIntent = turn.ParsedIntent,
            TerminalPath = turn.TerminalPath
        });
    }
}
