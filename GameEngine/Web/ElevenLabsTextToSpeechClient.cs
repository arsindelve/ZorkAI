using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Model.Interface;

namespace GameEngine.Web;

/// <summary>
///     <see cref="ITextToSpeechClient" /> backed by the ElevenLabs text-to-speech API.
///     <para>
///     The API key never leaves the server: the browser posts text to the game's own <c>narrate</c>
///     endpoint and this class makes the ElevenLabs call. The voice is fixed here too, so a caller cannot
///     spend the account's credits on an arbitrary voice.
///     </para>
///     <para>
///     Registered as a singleton so its <see cref="HttpClient" />, its resolved key and its small cache
///     survive across requests on a warm Lambda. The cache matters for cost, not speed: short replies such
///     as "Taken." or "You can't go that way." come back constantly, and every one is billed per character.
///     </para>
/// </summary>
public partial class ElevenLabsTextToSpeechClient(
    HttpClient httpClient,
    Func<Task<string?>> apiKeyProvider,
    string voiceId,
    ILogger<ElevenLabsTextToSpeechClient>? logger = null) : ITextToSpeechClient
{
    public const string ApiKeyEnvironmentVariable = "ELEVENLABS_API_KEY";
    public const string ApiKeySecretName = "ElevenLabsApiKey";

    /// <summary>
    ///     Flash is the low-latency model: the player is waiting on the voice after every command, and it
    ///     costs half the credits per character of the higher-fidelity models.
    /// </summary>
    public const string ModelId = "eleven_flash_v2_5";

    public const string OutputFormat = "mp3_44100_64";

    /// <summary>
    ///     Upper bound on what one request may speak. Ordinary turns are a sentence or two; this exists so
    ///     a long room description, or a caller abusing the public endpoint, cannot burn through the
    ///     month's credits in a handful of requests. Longer text is cut at a sentence boundary.
    /// </summary>
    public const int MaxCharacters = 1000;

    private const int MaxCachedEntries = 200;

    private readonly ConcurrentDictionary<string, NarrationAudio> _cache = new();
    private readonly SemaphoreSlim _keyLock = new(1, 1);
    private string? _apiKey;
    private bool _keyResolved;

    public async Task<NarrationAudio?> Synthesize(string text, CancellationToken cancellationToken = default)
    {
        var prepared = PrepareText(text);
        if (prepared.Length == 0)
            return null;

        if (_cache.TryGetValue(prepared, out var cached))
            return cached;

        var apiKey = await ResolveApiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
            return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://api.elevenlabs.io/v1/text-to-speech/{voiceId}?output_format={OutputFormat}");
            request.Headers.Add("xi-api-key", apiKey);
            request.Content = JsonContent.Create(new { text = prepared, model_id = ModelId });

            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger?.LogWarning("ElevenLabs text-to-speech returned {Status}.", (int)response.StatusCode);
                return null;
            }

            var audio = new NarrationAudio(
                await response.Content.ReadAsByteArrayAsync(cancellationToken),
                response.Content.Headers.ContentType?.MediaType ?? "audio/mpeg");

            // Crude bound rather than an LRU: once full, stop adding. A warm Lambda does not live long
            // enough for the cache's contents going stale to matter.
            if (_cache.Count < MaxCachedEntries)
                _cache.TryAdd(prepared, audio);

            return audio;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger?.LogWarning(ex, "ElevenLabs text-to-speech request failed.");
            return null;
        }
    }

    /// <summary>
    ///     Normalises game output for speech: collapses whitespace (the engine pads with newlines and
    ///     indentation for the transcript) and caps the length at <see cref="MaxCharacters" />, cutting at
    ///     the last sentence end that fits so the voice never stops mid-word.
    /// </summary>
    public static string PrepareText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var collapsed = Whitespace().Replace(text, " ").Trim();
        if (collapsed.Length <= MaxCharacters)
            return collapsed;

        var window = collapsed[..MaxCharacters];
        var sentenceEnd = window.LastIndexOfAny(['.', '!', '?']);
        return sentenceEnd > 0 ? window[..(sentenceEnd + 1)] : window.TrimEnd();
    }

    private async Task<string?> ResolveApiKey()
    {
        if (_keyResolved)
            return _apiKey;

        await _keyLock.WaitAsync();
        try
        {
            if (!_keyResolved)
            {
                try
                {
                    _apiKey = await apiKeyProvider();
                }
                catch (Exception ex)
                {
                    logger?.LogError(ex, "Could not resolve the ElevenLabs API key; narration is disabled.");
                    _apiKey = null;
                }

                _keyResolved = true;
            }

            return _apiKey;
        }
        finally
        {
            _keyLock.Release();
        }
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
