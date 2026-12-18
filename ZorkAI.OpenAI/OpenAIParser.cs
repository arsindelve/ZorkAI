using Microsoft.Extensions.Logging;
using Model;
using Model.AIParsing;
using Model.Intent;
using OpenAI.Chat;

namespace ZorkAI.OpenAI;

public class OpenAIParser : OpenAIClientBase, IAIParser
{
    public OpenAIParser(ILogger? logger) : base(logger)
    {
    }

    public OpenAIParser(ILogger? logger, IChatCompletionClient client) : base(logger, clientOverride: client)
    {
    }

    protected override string ModelName => AiModels.CommandParser;

    // Fixed seed so identical input yields the same parse across runs as far as the model allows
    // (best-effort reproducibility on top of temperature 0).
    private const long ParseSeed = 1024;

    public async Task<IntentBase> AskTheAIParser(string input, string locationDescription, string sessionId)
    {
        // NB: build via BuildSystemPrompt (string.Replace), never string.Format — the prompt embeds literal
        // { } in its JSON examples, which string.Format would throw a FormatException on.
        var systemPrompt = StructuredIntentParsing.BuildSystemPrompt(locationDescription, input);

        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(systemPrompt)
        };

        // Structured Outputs: the model must return JSON conforming to the strict schema. This guarantees
        // well-formed output with a valid intent/direction, so the old failure modes (malformed/duplicate
        // tags -> NullIntent or HTTP 500, out-of-vocabulary intent) can no longer occur. See
        // StructuredIntentParsing for the schema/contract rationale.
        // Seed is an evaluation-only API in the OpenAI SDK (OPENAI001); suppress locally. It only tightens
        // reproducibility and can be dropped without affecting the structured-output guarantee.
#pragma warning disable OPENAI001
        var options = new ChatCompletionOptions
        {
            Temperature = 0f,
            Seed = ParseSeed,
            ResponseFormat = ChatResponseFormat.CreateJsonSchemaFormat(
                jsonSchemaFormatName: "parsed_intent",
                jsonSchema: BinaryData.FromString(StructuredIntentParsing.JsonSchema),
                jsonSchemaIsStrict: true)
        };
#pragma warning restore OPENAI001

        // Client is the IChatCompletionClient seam (issue #460): CompleteChatAsync returns the response
        // text directly, so no ChatCompletion unwrapping here.
        string responseContent;
        try
        {
            responseContent = await Client!.CompleteChatAsync(messages, options);
        }
        catch (Exception ex)
        {
            // Self-hosted OpenAI-compatible servers (issue #383) talk to this same client, and some reject
            // a json_schema response format (or the evaluation-only seed) outright. Without this retry
            // every AI-parsed command would throw on those servers. Retry once with neither - the
            // structured prompt still asks for the same JSON object - exactly as
            // OpenAITakeAndDropListParser does.
            Logger?.LogDebug(ex, "Structured response format rejected; retrying without it.");
            responseContent = await Client!.CompleteChatAsync(messages, new ChatCompletionOptions { Temperature = 0f });
        }

        // Deserialize the JSON, render it to the canonical tag form, and reuse the existing, battle-tested
        // intent-construction pipeline. Invalid/truncated JSON degrades to NullIntent rather than throwing.
        // Local models (and the no-format retry above) wrap the object in code fences or prose, so extract
        // it first; clean cloud output passes through unchanged.
        return StructuredIntentParsing.ParseResponse(LlmJson.ExtractJsonObject(responseContent) ?? responseContent,
            input, Logger);
    }

    public string LanguageModel => ModelName;
}
