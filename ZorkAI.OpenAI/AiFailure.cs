using System.ClientModel;
using Microsoft.Extensions.Logging;

namespace ZorkAI.OpenAI;

/// <summary>
///     Reports a failed AI call so it cannot go unnoticed.
/// </summary>
/// <remarks>
///     The game deliberately survives AI failures - a character falls back to a canned line, a parser
///     to the plain command path - so a failure is invisible to the player and, unless reported, to
///     everyone else. When OpenAI retired gpt-4, Blather answered every line with his fallback for as
///     long as it took someone to notice. Every failure therefore goes through here: one error-level
///     line that starts with <see cref="Marker" /> and names the feature, the model, the HTTP status
///     and the error (OpenAI's <c>model_not_found</c> when a model has been retired). Search the logs
///     for the marker, or put a CloudWatch metric filter and alarm on it.
/// </remarks>
public static class AiFailure
{
    public const string Marker = "AI_FAILURE";

    /// <param name="logger">Where to report; when null the line goes to stderr, which Lambda also captures.</param>
    public static void Report(ILogger? logger, string feature, string model, Exception exception)
    {
        var status = exception switch
        {
            ClientResultException { Status: > 0 } clientError => clientError.Status.ToString(),
            IHasHttpStatus { Status: > 0 } withStatus => withStatus.Status.ToString(),
            _ => "none"
        };

        if (logger is null)
        {
            Console.Error.WriteLine(
                $"{Marker} feature={feature} model={model} status={status} error={exception.GetType().Name}: {exception.Message}");
            return;
        }

        logger.LogError(exception,
            Marker + " feature={Feature} model={Model} status={Status} error={ErrorType}: {ErrorMessage}",
            feature, model, status, exception.GetType().Name, exception.Message);
    }
}

/// <summary>
///     An exception from a non-OpenAI AI client that knows the HTTP status of the failed call, so
///     <see cref="AiFailure" /> can report it in the <c>status</c> field rather than as <c>none</c>.
/// </summary>
public interface IHasHttpStatus
{
    int Status { get; }
}

/// <summary>
///     Wraps every real OpenAI client so a failed call is reported through <see cref="AiFailure" /> before
///     it reaches whatever fallback the caller has. The exception is rethrown unchanged.
/// </summary>
public sealed class ReportingChatCompletionClient(
    IChatCompletionClient inner,
    string feature,
    string model,
    Func<ILogger?> logger) : IChatCompletionClient
{
    public async Task<string> CompleteChatAsync(IReadOnlyList<global::OpenAI.Chat.ChatMessage> messages,
        global::OpenAI.Chat.ChatCompletionOptions options)
    {
        try
        {
            return await inner.CompleteChatAsync(messages, options);
        }
        catch (Exception ex)
        {
            AiFailure.Report(logger(), feature, model, ex);
            throw;
        }
    }
}
