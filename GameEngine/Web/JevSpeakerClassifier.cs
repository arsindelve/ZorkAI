using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Model.Interface;

namespace GameEngine.Web;

/// <summary>
///     <see cref="ISpeakerClassifier" /> backed by Jev, TypeSafe AI's decision model. Jev writes no prose:
///     it answers typed questions about a passage by choosing from a fixed set of answers, with a
///     confidence for its choice - exactly the "who says this?" question, at a fraction of a chat
///     model's cost and latency. One request per turn: the turn is the state, each quote one question.
///     <para>
///     Registered as a singleton so its <see cref="HttpClient" /> and resolved key survive across requests.
///     </para>
/// </summary>
public class JevSpeakerClassifier(
    HttpClient httpClient,
    Func<Task<string?>> apiKeyProvider,
    ILogger<JevSpeakerClassifier>? logger = null,
    Func<DateTimeOffset>? clock = null) : ISpeakerClassifier
{
    public const string ApiKeyEnvironmentVariable = "TYPESAFE_API_KEY";
    public const string ApiKeySecretName = "TypeSafeApiKey";
    public const string Endpoint = "https://api.typesafe.ai/v1/systemone";

    /// <summary>Pinned, not "jev-latest", so a model update cannot quietly change who speaks what.</summary>
    public const string Model = "jev-1.13.0";

    /// <summary>How long to wait before looking for the key again after a lookup found none or failed.</summary>
    public static readonly TimeSpan KeyRetryInterval = TimeSpan.FromMinutes(1);

    private const string NoneDescription =
        "None of the above speaks it: a sign, label, screen, recording, announcement, title, someone " +
        "else, or it is not clear who speaks it.";

    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly SemaphoreSlim _keyLock = new(1, 1);
    private volatile string? _apiKey;
    private DateTimeOffset? _lastFailedLookup;

    public async Task<IReadOnlyList<SpeakerVerdict>?> Classify(string passage, IReadOnlyList<string> quotes,
        IReadOnlyDictionary<string, string> candidates, CancellationToken cancellationToken = default)
    {
        if (quotes.Count == 0)
            return [];

        var apiKey = await ResolveApiKey();
        if (apiKey is null)
            return null;

        var criteria = candidates.ToDictionary(c => c.Key, c => c.Value);
        criteria[SpeakerVerdict.None] = NoneDescription;

        var questions = quotes
            .Select((quote, i) => (Key: $"q{i}", Question: new
            {
                type = "choice",
                instructions = $"Who speaks this quoted phrase aloud in the passage: \"{quote}\"? Choose a " +
                               "character only when the passage makes it clear that they are the one saying it.",
                criteria
            }))
            .ToDictionary(q => q.Key, q => (object)q.Question);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.Add("Authorization", $"Bearer {apiKey}");
            request.Content = JsonContent.Create(new { model = Model, state = passage, questions });

            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger?.LogWarning("Jev returned {Status}.", (int)response.StatusCode);
                return null;
            }

            using var json = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var answers = json.RootElement.GetProperty("answers");

            var verdicts = new List<SpeakerVerdict>(quotes.Count);
            for (var i = 0; i < quotes.Count; i++)
            {
                var answer = answers.GetProperty($"q{i}");
                verdicts.Add(new SpeakerVerdict(
                    answer.GetProperty("choice").GetString() ?? SpeakerVerdict.None,
                    answer.GetProperty("confidence").GetDouble()));
            }

            return verdicts;
        }
        // Everything: a timeout, a network failure, an answer in an unexpected shape. The caller's answer
        // to any of them is the same - the narrator reads the turn.
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Jev speaker classification failed.");
            return null;
        }
    }

    /// <summary>
    ///     The key, looked up once and then kept; a lookup that finds nothing or fails is retried after
    ///     <see cref="KeyRetryInterval" /> rather than on every turn.
    /// </summary>
    private async Task<string?> ResolveApiKey()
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
            catch (Exception ex)
            {
                logger?.LogError(ex, "Could not resolve the TypeSafe API key; character voices are off for now.");
                key = null;
            }

            if (string.IsNullOrEmpty(key))
            {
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
