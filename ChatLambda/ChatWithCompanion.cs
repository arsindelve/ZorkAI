using System.Text.Json;
using System.Text.Json.Serialization;
using Amazon;
using Amazon.Lambda;
using Amazon.Lambda.Model;
using JetBrains.Annotations;
using Microsoft.Extensions.Logging;
using ZorkAI.OpenAI;

namespace ChatLambda;

public abstract class ChatWithCompanion
{
    private const string FunctionName = "Floyd-LangGraphFunction-GefcykaLqwp-MySimpleLambda-lBRzg1jLKvXP";
    private readonly IAmazonLambda _lambdaClient;

    protected ChatWithCompanion(IAmazonLambda? lambdaClient)
    {
        _lambdaClient = lambdaClient ?? CreateDefaultLambdaClient();
    }

    /// <summary>
    /// The assistant name to send to the Lambda function. Must be implemented by inheriting classes.
    /// </summary>
    protected abstract string AssistantName { get; }

    /// <summary>
    ///     Where failures are reported (see <see cref="AiFailure" />). Characters build their chat client
    ///     without one, so by default the report goes to stderr, which Lambda captures in CloudWatch.
    /// </summary>
    public ILogger? Logger { get; set; }

    private IAmazonLambda CreateDefaultLambdaClient()
    {
        // This will use the AWS credentials from the environment or AWS credential profile
        // It will automatically use credentials from:
        // - Environment variables (AWS_ACCESS_KEY_ID, AWS_SECRET_ACCESS_KEY)
        // - AWS credential profiles
        // - EC2 Instance Profiles if running on EC2
        // - ECS Task Role if running in ECS
        return new AmazonLambdaClient(RegionEndpoint.USEast1); // Adjust the region as needed
    }

    /// <summary>
    /// Sends a question to the companion Lambda function and returns the response.
    /// </summary>
    /// <param name="prompt">The question to ask the companion</param>
    /// <returns>The companion's response including message and metadata</returns>
    protected async Task<CompanionResponse> AskCompanionAsync(string prompt)
    {
        return await AskCompanionAsync(prompt, CancellationToken.None);
    }

    /// <summary>
    /// Sends a question to the companion Lambda function and returns the response.
    /// </summary>
    /// <param name="prompt">The question to ask the companion</param>
    /// <param name="cancellationToken">Cancellation token to cancel the operation</param>
    /// <returns>The companion's response including message and metadata</returns>
    private async Task<CompanionResponse> AskCompanionAsync(string prompt, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(prompt))
            throw new ArgumentException("Question cannot be empty", nameof(prompt));

        try
        {
            // Create the request payload
            var request = new
            {
                prompt,
                assistant = AssistantName
            };

            // Serialize the request to JSON
            var requestJson = JsonSerializer.Serialize(request);

            // Set up the Lambda invoke request
            var invokeRequest = new InvokeRequest
            {
                FunctionName = FunctionName,
                Payload = requestJson
            };

            // Invoke the Lambda function, which calls a model: report it (see AiCallMeter).
            var call = new AiCall(AiCallMeter.Lambda, AssistantName);
            AiCallMeter.Current?.BeforeCall(call);
            var response = await _lambdaClient.InvokeAsync(invokeRequest, cancellationToken);
            AiCallMeter.Current?.AfterCall(call, 0, 0);

            // Process the response
            if (response.StatusCode != 200)
                throw new Exception($"Lambda invocation failed with status code: {response.StatusCode}");

            // Read the response payload
            using var reader = new StreamReader(response.Payload);
            var responseJson = await reader.ReadToEndAsync(cancellationToken);

            // Parse the Lambda response (body is a JSON string that needs to be deserialized)
            var lambdaResponse = JsonSerializer.Deserialize<LambdaResponseWrapper>(responseJson);

            if (lambdaResponse == null)
                throw new Exception("Failed to deserialize Lambda response");

            // The AWS invocation can succeed (outer HTTP 200) while the Lambda itself reports a
            // failure in its OWN envelope - e.g. {"statusCode":500,"body":"{\"error\":\"Error code:
            // 404\"}"} when its upstream OpenAI call fails. Surface that verbatim instead of
            // pressing on to dereference a body that never carried a result: the old code did the
            // latter and threw a NullReferenceException, which masked the real cause and reached the
            // player as the generic "Floyd doesn't understand" fallback (issue #562).
            if (lambdaResponse.StatusCode is < 200 or >= 300)
                throw new Exception(
                    $"{AssistantName} Lambda reported status {lambdaResponse.StatusCode}: {lambdaResponse.Body}");

            // Parse the body content (which is a JSON string)
            var bodyContent = JsonSerializer.Deserialize<BodyContent>(lambdaResponse.Body);

            // Null-safe through Results as well: an error or otherwise degenerate body deserializes
            // to a BodyContent whose Results is null, so the '?.' has to guard THAT hop, not just
            // bodyContent - guarding only the first hop was the NullReferenceException above.
            if (bodyContent?.Results?.Response == null)
                throw new Exception("Failed to extract message from Lambda response");

            // Map the internal metadata to the public metadata type
            CompanionMetadata? metadata = bodyContent.Results.Metadata != null
                ? new CompanionMetadata(
                    bodyContent.Results.Metadata.AssistantType,
                    bodyContent.Results.Metadata.Parameters)
                : null;

            return new CompanionResponse(bodyContent.Results.Response, metadata);
        }
        catch (Exception ex)
        {
            // Reported here because every caller (Floyd, Blather, the Ambassador) swallows this into a
            // canned in-character line, which is how a retired model once went unnoticed.
            AiFailure.Report(Logger, $"{AssistantName} chat", FunctionName, ex);
            throw new Exception($"Error communicating with {AssistantName} Lambda: {ex.Message}", ex);
        }
    }

    // Records for JSON deserialization
    private record LambdaResponseWrapper(
        [property: JsonPropertyName("statusCode")]
        int StatusCode,
        [property: JsonPropertyName("body")] string Body
    );

    private record BodyContent(
        [property: JsonPropertyName("results")]
        Results? Results
    );

    [UsedImplicitly]
    private record Results(
        [property: JsonPropertyName("single_message")]
        string Response,
        [property: JsonPropertyName("metadata")]
        Metadata? Metadata
    );

    [UsedImplicitly]
    private record Metadata(
        [property: JsonPropertyName("assistant_type")]
        string AssistantType,
        [property: JsonPropertyName("parameters")]
        Dictionary<string, object>? Parameters
    );
}

/// <summary>
/// Response from a companion Lambda function including the message and optional metadata.
/// </summary>
public record CompanionResponse(
    string Message,
    CompanionMetadata? Metadata
);

/// <summary>
/// Metadata about the companion's response including assistant type and parameters.
/// </summary>
public record CompanionMetadata(
    string AssistantType,
    Dictionary<string, object>? Parameters
);