using System.Text;
using System.Text.RegularExpressions;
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

        // Add context from the last few turns
        if (LastFiveInputOutputs.Count > 0)
            messages.Add(new SystemChatMessage(RecentTurnsMessage(LastFiveInputOutputs)));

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
        responseContent = StripMarkdownEmphasis(NormalizeQuotes(responseContent));

        OnGenerate?.Invoke();
        Log(request, responseContent, SystemPrompt + systemPromptAddendum);

        return responseContent;
    }

    /// <summary>
    ///     The game's recent turns as the narrator sees them (issue #609). They used to go out newest first,
    ///     unnumbered, as "the player's last five interactions with the narrator", so "two turns ago" and
    ///     "the previous reply" were ambiguous, engine text was passed off as the narrator's, and nothing
    ///     said the narrator could answer from them - while the game's system prompt says to remind a player
    ///     who mentions "contemporary ideas" that this is a fantasy game, which caught "repeat what you told
    ///     me" too. Oldest first and numbered, the last one is the turn just before the current input.
    /// </summary>
    private static string RecentTurnsMessage(IReadOnlyList<(string Input, string Output, bool WasGenerated)> turns)
    {
        StringBuilder message = new();
        message.AppendLine(
            $"Here are the game's recent turns, oldest first. Turn {turns.Count} is the most recent: it came just " +
            "before the player's current input. \"player\" is what the player typed; \"game\" is everything the game " +
            "printed in reply, including what you wrote. These turns are part of the game: when the player answers " +
            "something in them or asks about them, respond from them. That is not an out-of-game question.");

        for (var i = 0; i < turns.Count; i++)
        {
            message.AppendLine();
            message.AppendLine($"Turn {i + 1} - player: {turns[i].Input}");
            message.AppendLine($"Turn {i + 1} - game: {turns[i].Output.Trim()}");
        }

        return message.ToString();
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

    /// <summary>
    ///     Removes markdown bold and italic markers (<c>**x**</c>, <c>*x*</c>) and keeps the words. No client
    ///     renders markdown, so the player would see the asterisks. Answering from the recent turns (issue
    ///     #609) made the narrator emphasize the answer ("It was **4524**") in about one reply in six. A lone
    ///     asterisk, as in "7*3", is left alone. Pure function, unit-tested.
    /// </summary>
    public static string StripMarkdownEmphasis(string text)
    {
        text = BoldMarkup.Replace(text, "$1");
        return ItalicMarkup.Replace(text, "$1");
    }

    private static readonly Regex BoldMarkup = new(@"\*\*(\S(?:.*?\S)?)\*\*", RegexOptions.Compiled);

    // An opening "*" not preceded by a word character and a closing "*" not followed by one, with no
    // space just inside either, so "7*3" and "a * b" survive.
    private static readonly Regex ItalicMarkup = new(@"(?<![\w*])\*(\S(?:[^*]*?\S)?)\*(?![\w*])", RegexOptions.Compiled);
}
