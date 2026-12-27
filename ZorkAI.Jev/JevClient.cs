using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ZorkAI.OpenAI;

namespace ZorkAI.Jev;

/// <summary>
///     The one place that talks to Jev's API. Features build their questions and read typed answers; the
///     HTTP call, the key, failure reporting and the response shape all live here.
///     <para>
///     Register it as a singleton so its <see cref="HttpClient" /> and resolved key survive across requests.
///     Give the <see cref="HttpClient" /> a short timeout: callers are waiting on a player's turn.
///     </para>
/// </summary>
/// <param name="httpClient">Sends the request; tests pass one with a stub handler.</param>
/// <param name="apiKeyProvider">Looks up the key, see <see cref="JevApiKey.Provider" />. Null or empty means none.</param>
/// <param name="logger">Where failures go; see <see cref="AiFailure" />.</param>
/// <param name="clock">For tests of the key-retry interval.</param>
/// <param name="keyLookupTimeout">How long a key lookup may take; null for <see cref="DefaultKeyLookupTimeout" />.</param>
public class JevClient(
    HttpClient httpClient,
    Func<Task<string?>> apiKeyProvider,
    ILogger<JevClient>? logger = null,
    Func<DateTimeOffset>? clock = null,
    TimeSpan? keyLookupTimeout = null) : IJevClient
{
    public const string Endpoint = "https://api.typesafe.ai/v1/systemone";

    /// <summary>
    ///     Pinned rather than "jev-latest", so a model release cannot quietly change any decision the game
    ///     makes. Move it deliberately, after rerunning the Jev integration tests.
    /// </summary>
    public const string DefaultModel = "jev-1.13.0";

    /// <summary>
    ///     How long to wait before looking for the key again after a lookup found none or failed, or Jev
    ///     rejected the key.
    /// </summary>
    public static readonly TimeSpan KeyRetryInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    ///     The longest a key lookup may hold up a turn. The provider can be a Secrets Manager call with the
    ///     AWS SDK's own, much longer, timeouts and retries, and the HttpClient's timeout does not cover it.
    /// </summary>
    public static readonly TimeSpan DefaultKeyLookupTimeout = TimeSpan.FromSeconds(5);

    private readonly TimeSpan _keyLookupTimeout = keyLookupTimeout ?? DefaultKeyLookupTimeout;
    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly SemaphoreSlim _keyLock = new(1, 1);
    private volatile string? _apiKey;
    private DateTimeOffset? _lastFailedLookup;

    public async Task<IReadOnlyDictionary<string, JevAnswer>?> AskAsync(string feature, object state,
        IReadOnlyDictionary<string, JevQuestion> questions, string? model = null,
        CancellationToken cancellationToken = default)
    {
        if (questions.Count == 0)
            return new Dictionary<string, JevAnswer>();

        model ??= DefaultModel;

        try
        {
            // Inside the try, so a caller that cancels while the key is being looked up gets a quiet null.
            var apiKey = await ResolveApiKey(feature, model, cancellationToken);
            if (apiKey is null)
                return null;

            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            try
            {
                request.Headers.Add("Authorization", $"Bearer {apiKey}");
            }
            // A key that cannot even be sent (a stray newline in the secret) will never work: forget it,
            // so a corrected secret is read again after KeyRetryInterval.
            catch (FormatException)
            {
                await ForgetApiKey(apiKey);
                throw;
            }

            request.Content = JsonContent.Create(new
            {
                model,
                state,
                questions = questions.ToDictionary(q => q.Key, q => new
                {
                    type = q.Value.Type,
                    instructions = q.Value.Instructions,
                    criteria = q.Value.Criteria
                })
            });

            var call = new AiCall(AiCallMeter.Jev, model);
            var meter = AiCallMeter.Current;
            meter?.BeforeCall(call);

            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // Jev rejected the key. Forget it, or a revoked key would be sent on every turn until the
                // Lambda is recycled, and a corrected or rotated secret would never be picked up.
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    await ForgetApiKey(apiKey);

                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                throw new JevRequestException((int)response.StatusCode, body);
            }

            using var json = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var answers = json.RootElement.GetProperty("answers");
            meter?.AfterCall(call, Usage(json.RootElement, "input_tokens"), Usage(json.RootElement, "output_tokens"));

            return questions.ToDictionary(q => q.Key, q => ReadAnswer(answers.GetProperty(q.Key), q.Value));
        }
        // The caller stopped waiting (e.g. the turn moved on). Not a fault of Jev's, so no alarm.
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        // A meter refused the call (see AiCallMeter). Nothing is wrong with Jev, so no alarm.
        catch (AiCallRefusedException)
        {
            return null;
        }
        // Everything else: an HTTP error, our HttpClient's timeout, a network failure, an answer in an
        // unexpected shape or a missing one. The caller's answer to all of them is its fallback, so they
        // must be reported or a broken key or retired model would go unnoticed.
        catch (Exception ex)
        {
            AiFailure.Report(logger, feature, model, ex);
            return null;
        }
    }

    // For the meter only: a response without usage counts as zero, never as a failed call.
    private static int Usage(JsonElement root, string name) =>
        root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object &&
        usage.TryGetProperty(name, out var value) && value.TryGetInt32(out var count)
            ? count
            : 0;

    private static JevAnswer ReadAnswer(JsonElement answer, JevQuestion question)
    {
        var type = answer.GetProperty("type").GetString() ?? "";

        double? Number(string name) =>
            answer.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
                ? value.GetDouble()
                : null;

        // Optional and informational, so an entry that is not a number is skipped rather than allowed to
        // throw away the decision itself.
        IReadOnlyDictionary<string, double>? probabilities = null;
        if (answer.TryGetProperty("probabilities", out var p) && p.ValueKind == JsonValueKind.Object)
        {
            var parsed = new Dictionary<string, double>();
            foreach (var option in p.EnumerateObject())
                if (option.Value.ValueKind == JsonValueKind.Number && option.Value.TryGetDouble(out var probability))
                    parsed.TryAdd(option.Name, probability);
            probabilities = parsed;
        }

        var choice = answer.TryGetProperty("choice", out var c) && c.ValueKind == JsonValueKind.String
            ? c.GetString()
            : null;

        // Checked against the question asked, not only against the answer's own claims: an answer of
        // another type, or a choice outside the options, would reach the caller as a null Noul or an
        // unknown key, which it would silently read as "no" or route to the wrong branch.
        if (type != question.Type)
            throw new JsonException($"A {question.Type} question got a '{type}' answer.");

        // An answer that lacks the field its own type promises is malformed, not "no decision".
        if (type == "noul" && Number("noul") is null)
            throw new JsonException("A noul answer had no numeric 'noul' field.");
        if (type == "choice" && choice is null)
            throw new JsonException("A choice answer had no 'choice' field.");
        if (type == "choice" && question.Criteria is IReadOnlyDictionary<string, string> options &&
            !options.ContainsKey(choice!))
            throw new JsonException($"A choice answer picked '{choice}', which is not one of the options.");

        return new JevAnswer(type, Number("noul"), choice, Number("confidence"), probabilities,
            answer.GetRawText());
    }

    /// <summary>
    ///     The key, looked up once and then kept. A lookup that finds nothing or fails is retried after
    ///     <see cref="KeyRetryInterval" />, not on every turn.
    /// </summary>
    private async Task<string?> ResolveApiKey(string feature, string model, CancellationToken cancellationToken)
    {
        if (_apiKey is { } known)
            return known;

        // Cancellable, so a caller that gives up is not left queued behind another request's lookup.
        await _keyLock.WaitAsync(cancellationToken);
        try
        {
            if (_apiKey is { } resolved)
                return resolved;

            if (_lastFailedLookup is { } failedAt && _now() - failedAt < KeyRetryInterval)
                return null;

            string? key;
            try
            {
                // Bounded, because a player's turn is waiting. An abandoned lookup keeps running in the
                // background; its result is simply not used.
                key = (await apiKeyProvider().WaitAsync(_keyLookupTimeout, cancellationToken))?.Trim();
            }
            // The caller gave up; that is not a failed lookup, so no report and no retry delay.
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            // In the cloud this is a missing, blank, unreadable or too-slow secret: a deployment fault, so
            // report it.
            catch (Exception ex)
            {
                AiFailure.Report(logger, feature, model, ex);
                key = null;
            }

            if (string.IsNullOrEmpty(key))
            {
                // No key at all is normal when self-hosted (no variable set), so only a warning.
                logger?.LogWarning("No TypeSafe API key ({Variable} or the {Secret} secret); {Feature} falls back.",
                    JevApiKey.EnvironmentVariable, JevApiKey.SecretName, feature);
                _lastFailedLookup = _now();
                return null;
            }

            _apiKey = key;
            return key;
        }
        finally
        {
            _keyLock.Release();
        }
    }

    /// <summary>
    ///     Drops a key Jev cannot use, and waits <see cref="KeyRetryInterval" /> before reading it again, so
    ///     a bad key costs one report a minute rather than one per turn.
    /// </summary>
    private async Task ForgetApiKey(string rejected)
    {
        await _keyLock.WaitAsync();
        try
        {
            // Only if no other request has already replaced it.
            if (_apiKey != rejected)
                return;

            _apiKey = null;
            _lastFailedLookup = _now();
        }
        finally
        {
            _keyLock.Release();
        }
    }
}

/// <summary>Jev answered with an HTTP error. The message carries the status and Jev's error body.</summary>
public class JevRequestException(int status, string body)
    : Exception($"Jev returned HTTP {status}: {(body.Length > 300 ? body[..300] : body)}"), IHasHttpStatus
{
    public int Status { get; } = status;
}
