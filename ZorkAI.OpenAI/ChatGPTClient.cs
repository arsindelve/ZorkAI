using System.Text;
using CloudWatch;
using CloudWatch.Model;
using Microsoft.Extensions.Logging;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using OpenAI.Chat;

namespace ZorkAI.OpenAI;

/// <summary>
///     Represents a client for interacting with ZorkAI.OpenAI API to generate text.
/// </summary>
public class ChatGPTClient : OpenAIClientBase, IGenerationClient
{
    public ChatGPTClient(ILogger? logger) : base(logger)
    {
    }

    public ChatGPTClient(ILogger? logger, IChatCompletionClient client,
        IChatCompletionClient? companionClient = null) : base(logger, clientOverride: client)
    {
        _companionClient = companionClient;
    }

    protected override string ModelName => AiModels.Narrator;

    // Companion speech (Floyd's chatter) runs on a cheaper, equally-fast model. It is a short,
    // throwaway, in-character one-liner that does not need the narrator's model - and at ~1,130
    // input tokens vs ~25 output, this is ~7x cheaper per call with equal latency and quality.
    // NOTE: confirm this id is enabled on the account before deploying.
    private const string CompanionModelName = AiModels.CompanionSpeech;

    private IChatCompletionClient? _companionClient;

    private IChatCompletionClient? CompanionClient =>
        _companionClient ??= CreateAdditionalClient(CompanionModelName);

    public Action? OnGenerate { get; set; }

    public bool IsDisabled { get; set; }

    public string? SystemPrompt { private get; set; }

    public List<(string, string, bool)> LastFiveInputOutputs { get; set; } = new();

    public Guid TurnCorrelationId { get; set; }

    public ICloudWatchLogger<GenerationLog>? CloudWatchLogger { get; set; }

    /// <summary>
    ///     Completes a chat conversation using the ZorkAI.OpenAI API.
    /// </summary>
    /// <param name="request">The request object containing the system and user messages for the chat conversation.</param>
    /// <param name="systemPromptAddendum"></param>
    /// <returns>The generated response message from the chat conversation.</returns>
    public async Task<string> GenerateNarration(Request request, string systemPromptAddendum)
    {
        if (IsDisabled)
            return "This action or command has no effect on the game. ";

        Logger?.LogDebug($"Sending request of type: {request.GetType().Name} ");

        var messages = new List<ChatMessage>();

        // Add system prompt
        messages.Add(new SystemChatMessage(SystemPrompt + systemPromptAddendum));

        // Add context from last interactions
        var reverse = LastFiveInputOutputs.ToList();
        reverse.Reverse();

        StringBuilder lastInputs = new();
        lastInputs.AppendLine(
            "For reference and context, here are the player's last five interactions with the narrator:");

        foreach (var tuple in reverse) lastInputs.AppendLine($"Input: {tuple.Item1}. Output: {tuple.Item2}");

        messages.Add(new SystemChatMessage(lastInputs.ToString()));

        // Add the most recent request
        messages.Add(new UserChatMessage(request.UserMessage));

        Logger?.LogDebug(request.UserMessage);

        var options = new ChatCompletionOptions
        {
            Temperature = request.Temperature
        };

        var responseContent = await Client!.CompleteChatAsync(messages, options);

        if (string.IsNullOrEmpty(responseContent))
            return "The narrator is silent. ";

        // gpt-5.4 writes typographic quotes now and then; gpt-4o, the narrator before it, did not.
        responseContent = NormalizeQuotes(responseContent);

        OnGenerate?.Invoke();
        Log(request, responseContent, SystemPrompt + systemPromptAddendum);

        return responseContent;
    }

    private void Log(Request request, string responseContent, string systemMessage)
    {
        if (!string.IsNullOrEmpty(request.UserMessage))
            CloudWatchLogger?.WriteLogEvents(new GenerationLog
            {
                SystemPrompt = systemMessage,
                Temperature = request.Temperature,
                LanguageModel = ModelName,
                UserPrompt = request.UserMessage,
                Response = responseContent,
                TurnCorrelationId = TurnCorrelationId.ToString()
            });
    }

    public async Task<string> GenerateCompanionSpeech(CompanionRequest request)
    {
        if (IsDisabled)
            return "This action or command has no effect on the game. ";

        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(request.SystemMessage),
            new UserChatMessage(request.UserMessage)
        };

        var options = new ChatCompletionOptions
        {
            Temperature = request.Temperature
        };

        // Companion speech runs on a cheaper model. If that model is unavailable or misconfigured,
        // degrade gracefully to the narrator's model rather than throwing - keeping with the codebase's
        // "graceful degradation when AI services unavailable" principle.
        string responseContent;
        try
        {
            responseContent = await (CompanionClient ?? Client)!.CompleteChatAsync(messages, options);
        }
        catch (Exception ex) when (CompanionClient is not null && Client is not null)
        {
            Logger?.LogWarning(ex,
                "Companion model '{Model}' failed; falling back to the narrator model.", CompanionModelName);
            responseContent = await Client.CompleteChatAsync(messages, options);
        }

        if (string.IsNullOrEmpty(responseContent))
            return "Your companion says nothing. ";

        responseContent = NormalizeQuotes(responseContent);

        Log(request, responseContent, request.SystemMessage);

        return responseContent;
    }

    /// <summary>
    ///     Some models occasionally emit typographic (curly) quotes; normalize to straight quotes so
    ///     downstream rendering and any quote-based handling stay consistent. Pure function, unit-tested.
    /// </summary>
    public static string NormalizeQuotes(string text) =>
        text.Replace('“', '"').Replace('”', '"').Replace('‘', '\'').Replace('’', '\'');
}
