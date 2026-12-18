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
public class JevClient(
    HttpClient httpClient,
    Func<Task<string?>> apiKeyProvider,
    ILogger<JevClient>? logger = null,
    Func<DateTimeOffset>? clock = null) : IJevClient
{
    public const string Endpoint = "https://api.typesafe.ai/v1/systemone";

    /// <summary>
    ///     Pinned rather than "jev-latest", so a model release cannot quietly change any decision the game
    ///     makes. Move it deliberately, after rerunning the Jev integration tests.
    /// </summary>
    public const string DefaultModel = "jev-1.13.0";

    /// <summary>How long to wait before looking for the key again after a lookup found none or failed.</summary>
    public static readonly TimeSpan KeyRetryInterval = TimeSpan.FromMinutes(1);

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

        var apiKey = await ResolveApiKey(feature, model);
        if (apiKey is null)
            return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.Add("Authorization", $"Bearer {apiKey}");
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

            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                throw new JevRequestException((int)response.StatusCode, body);
            }

            using var json = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var answers = json.RootElement.GetProperty("answers");

            return questions.Keys.ToDictionary(key => key, key => ReadAnswer(answers.GetProperty(key)));
        }
        // The caller stopped waiting (e.g. the turn moved on). Not a fault of Jev's, so no alarm.
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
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

    private static JevAnswer ReadAnswer(JsonElement answer)
    {
        var type = answer.GetProperty("type").GetString() ?? "";

        double? Number(string name) =>
            answer.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
                ? value.GetDouble()
                : null;

        IReadOnlyDictionary<string, double>? probabilities = null;
        if (answer.TryGetProperty("probabilities", out var p) && p.ValueKind == JsonValueKind.Object)
            probabilities = p.EnumerateObject().ToDictionary(o => o.Name, o => o.Value.GetDouble());

        var choice = answer.TryGetProperty("choice", out var c) && c.ValueKind == JsonValueKind.String
            ? c.GetString()
            : null;

        // An answer that lacks the field its own type promises is malformed, not "no decision".
        if (type == "noul" && Number("noul") is null)
            throw new JsonException("A noul answer had no numeric 'noul' field.");
        if (type == "choice" && choice is null)
            throw new JsonException("A choice answer had no 'choice' field.");

        return new JevAnswer(type, Number("noul"), choice, Number("confidence"), probabilities,
            answer.GetRawText());
    }

    /// <summary>
    ///     The key, looked up once and then kept. A lookup that finds nothing or fails is retried after
    ///     <see cref="KeyRetryInterval" />, not on every turn.
    /// </summary>
    private async Task<string?> ResolveApiKey(string feature, string model)
    {
        if (_apiKey is { } known)
            return known;

        await _keyLock.WaitAsync();
        try
        {
            if (_apiKey is { } resolved)
                return resolved;

            if (_lastFailedLookup is { } failedAt && _now() - failedAt < KeyRetryInterval)
                return null;

            string? key;
            try
            {
                key = (await apiKeyProvider())?.Trim();
            }
            // In the cloud this is a missing or unreadable secret: a deployment fault, so report it.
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
}

/// <summary>Jev answered with an HTTP error. The message carries the status and Jev's error body.</summary>
public class JevRequestException(int status, string body)
    : Exception($"Jev returned HTTP {status}: {(body.Length > 300 ? body[..300] : body)}")
{
    public int Status { get; } = status;
}
