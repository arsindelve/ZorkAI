using System.ClientModel.Primitives;
using System.Text.Json;

namespace ZorkAI.OpenAI;

/// <summary>One paid model call: who serves it and which model it asks for.</summary>
/// <param name="Provider">One of the <see cref="AiCallMeter" /> provider names.</param>
/// <param name="Model">The model id, or for the Floyd Lambda the assistant it runs.</param>
public readonly record struct AiCall(string Provider, string Model);

/// <summary>
///     Sees every model call this process makes, just before it is sent and once it has answered. See
///     <see cref="AiCallMeter" />.
/// </summary>
public interface IAiCallMeter
{
    /// <summary>Called before the request is sent. Throw <see cref="AiCallRefusedException" /> to stop it.</summary>
    void BeforeCall(AiCall call);

    /// <summary>Called when the provider answered. The token counts are zero where it does not report them.</summary>
    void AfterCall(AiCall call, int inputTokens, int outputTokens);
}

/// <summary>Thrown by a meter to stop a call from being sent. Callers treat it like any failed call.</summary>
public sealed class AiCallRefusedException(string message) : Exception(message);

/// <summary>
///     The one place every model call reports to: OpenAI (and any OpenAI-compatible server), Jev and the
///     Floyd Lambda. Nothing is installed in production. The integration tests install a meter that counts
///     calls and tokens and refuses any call over its budget, so a run cannot spend more than it was allowed
///     however the clients were built (the engine builds several of its own).
/// </summary>
/// <remarks>
///     The hooks live where a client cannot be built around them: <see cref="OpenAIEndpointSettings.CreateClient" />
///     for every OpenAI <c>ChatClient</c>, <c>JevClient.AskAsync</c>, and the two Lambda invocations in
///     <c>ChatLambda</c>. A new kind of paid call must report here too.
/// </remarks>
public static class AiCallMeter
{
    public const string OpenAI = "openai";

    /// <summary>An OpenAI-compatible server at a custom endpoint (LM Studio, Ollama...): metered, but not paid for.</summary>
    public const string SelfHosted = "self-hosted";

    public const string Jev = "jev";
    public const string Lambda = "lambda";

    private static volatile IAiCallMeter? _current;

    /// <summary>The meter in effect, or null for none. Process-wide.</summary>
    public static IAiCallMeter? Current
    {
        get => _current;
        set => _current = value;
    }
}

/// <summary>
///     Reports each OpenAI request to <see cref="AiCallMeter.Current" />. Added once per logical call, so the
///     SDK's own retries of a failed request are not counted again.
/// </summary>
internal sealed class AiCallMeterPolicy(AiCall call) : PipelinePolicy
{
    public override void Process(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex)
    {
        var meter = AiCallMeter.Current;
        meter?.BeforeCall(call);
        ProcessNext(message, pipeline, currentIndex);
        Report(meter, message);
    }

    public override async ValueTask ProcessAsync(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline,
        int currentIndex)
    {
        var meter = AiCallMeter.Current;
        meter?.BeforeCall(call);
        await ProcessNextAsync(message, pipeline, currentIndex).ConfigureAwait(false);
        Report(meter, message);
    }

    private void Report(IAiCallMeter? meter, PipelineMessage message)
    {
        if (meter is null || message.Response is not { IsError: false } response)
            return;

        var (input, output) = ReadUsage(response);
        meter.AfterCall(call, input, output);
    }

    // The counts are for the meter only: a body that cannot be read (a streamed one, or a server that
    // reports no usage) must never fail the call it belongs to.
    private static (int Input, int Output) ReadUsage(PipelineResponse response)
    {
        try
        {
            using var json = JsonDocument.Parse(response.Content);
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
                return (0, 0);

            return (Count(usage, "prompt_tokens"), Count(usage, "completion_tokens"));
        }
        catch (Exception)
        {
            return (0, 0);
        }

        static int Count(JsonElement usage, string name) =>
            usage.TryGetProperty(name, out var value) && value.TryGetInt32(out var count) ? count : 0;
    }
}
