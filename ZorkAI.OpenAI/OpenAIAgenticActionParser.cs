using System.ClientModel;
using Microsoft.Extensions.Logging;
using Model;
using Model.AIParsing;
using Newtonsoft.Json;

namespace ZorkAI.OpenAI;

/// <summary>
/// Production implementation of the agentic fall-through narrator seam (issue #136). Asks a small,
/// cheap model - in JSON mode, offering exactly the two tools the engine has hands for - whether an
/// unhandled action on a held item plausibly drops or destroys it, grounded strictly in the live
/// location description and inventory passed in.
/// </summary>
public class OpenAIAgenticActionParser : OpenAIClientBase, IAgenticActionParser
{
    /// <summary>
    ///     The seam sits in front of the ordinary narrator, so it must fail fast: past this it gives up
    ///     and the turn falls back to narration-only instead of stacking timeouts.
    /// </summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    public OpenAIAgenticActionParser(ILogger? logger) : base(logger)
    {
    }

    /// <summary>Test seam: drive the parser with a stub client, no credentials or network.</summary>
    public OpenAIAgenticActionParser(ILogger? logger, IChatCompletionClient client)
        : base(logger, clientOverride: client)
    {
    }

    protected override string ModelName => AiModels.AgenticNarrator;

    public async Task<AgenticActionResult> Resolve(AgenticActionRequest request)
    {
        var prompt = string.Format(ParsingHelper.AgenticActionUserPrompt, request.LocationDescription,
            request.InventoryDescription, request.PlayerInput,
            string.IsNullOrWhiteSpace(request.SystemPromptAddendum) ? "(none)" : request.SystemPromptAddendum,
            RecentTurns(request.RecentTurns));

        AgenticResponse? response;
        try
        {
            // Deflection-narrator discipline (see Request.DeflectionTemperature): low creativity so
            // the narrator can't embellish its way into an ungrounded tool call.
            response = await CompleteJsonChatAsync<AgenticResponse>(prompt, 0.4f, Timeout);
        }
        catch (Exception ex) when (ex is not ClientResultException)
        {
            // A failed OpenAI call is already reported by the reporting client; anything else (a
            // timeout, a bug here) is reported now, before the engine's quiet fallback hides it.
            AiFailure.Report(Logger, GetType().Name, ModelName, ex);
            throw;
        }

        if (response is null)
            return new AgenticActionResult(string.Empty, []);

        var toolCalls = (response.ToolCalls ?? [])
            .Select(ToToolCall)
            .Where(toolCall => toolCall is not null)
            .Cast<AgenticToolCall>()
            .ToList();

        Logger?.LogDebug("Agentic narrator for \"{Input}\": {Count} tool call(s), narration: {Narration}",
            request.PlayerInput, toolCalls.Count, response.Narration);

        return new AgenticActionResult(response.Narration ?? string.Empty, toolCalls);
    }

    private static string RecentTurns(IReadOnlyList<(string Input, string Output, bool Generated)>? turns)
    {
        if (turns is not { Count: > 0 })
            return "(none)";

        return string.Join(Environment.NewLine, turns.Select(t => $"Input: {t.Input}. Output: {t.Output}"));
    }

    private static AgenticToolCall? ToToolCall(RawToolCall? raw)
    {
        // A null entry ("tool_calls": [null]) is no tool - never a crash that discards the narration.
        if (string.IsNullOrWhiteSpace(raw?.Target))
            return null;

        // Unknown tool names are dropped rather than guessed at - the engine only has two hands,
        // and a hallucinated third tool must never turn into a state change.
        return raw.Tool?.Trim().ToLowerInvariant() switch
        {
            "drop" => new AgenticToolCall(AgenticTool.Drop, raw.Target),
            "destroy" => new AgenticToolCall(AgenticTool.Destroy, raw.Target),
            _ => null
        };
    }

    private class AgenticResponse
    {
        [JsonProperty("narration")] public string? Narration { get; set; }

        [JsonProperty("tool_calls")] public List<RawToolCall?>? ToolCalls { get; set; }
    }

    private class RawToolCall
    {
        [JsonProperty("tool")] public string? Tool { get; set; }

        [JsonProperty("target")] public string? Target { get; set; }
    }
}
