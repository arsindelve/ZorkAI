using Microsoft.Extensions.Logging;
using Model;
using Model.AIParsing;
using Newtonsoft.Json;
using OpenAI.Chat;

namespace ZorkAI.OpenAI;

public class OpenAITakeAndDropListParser : OpenAIClientBase, IAITakeAndAndDropParser
{
    public OpenAITakeAndDropListParser(ILogger? logger) : base(logger)
    {
    }

    public OpenAITakeAndDropListParser(ILogger? logger, IChatCompletionClient client)
        : base(logger, clientOverride: client)
    {
    }

    protected override string ModelName => AiModels.TakeAndDropParser;

    public async Task<string[]> GetListOfItemsToTake(string input, string locationDescription)
    {
        return await Go(locationDescription, input, ParsingHelper.TakeUserPrompt);
    }

    public async Task<string[]> GetListOfItemsToDrop(string input, string inventoryDescription)
    {
        return await Go(inventoryDescription, input, ParsingHelper.DropUserPrompt);
    }

    private async Task<string[]> Go(string formatStringOne, string formatStringTwo, string promptName)
    {
        var prompt = string.Format(promptName, formatStringOne, formatStringTwo);

        // Shared JSON-mode plumbing (issue #383 format-rejection retry, fence-tolerant parsing).
        var result = await CompleteJsonChatAsync<ItemsResponse>(prompt);
        return result?.Items ?? [];
    }

    /// <summary>
    ///     Parses the items array out of model output, tolerating the code fences and surrounding
    ///     prose that local models emit without a JSON response format. Public and static so it is
    ///     unit-testable without a model.
    /// </summary>
    public static string[] ParseItems(string? raw)
    {
        var json = LlmJson.ExtractJsonObject(raw);
        if (json is null)
            return [];

        try
        {
            var result = JsonConvert.DeserializeObject<ItemsResponse>(json);
            return result?.Items ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private class ItemsResponse
    {
        [JsonProperty("items")]
        public string[] Items { get; set; } = [];
    }
}
