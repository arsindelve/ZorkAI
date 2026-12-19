using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Model.Interface;

namespace GameEngine.Web;

/// <summary>
///     <see cref="ITextToSpeechClient" /> backed by the ElevenLabs text-to-speech API.
///     <para>
///     The API key never leaves the server: the browser posts a signed game response to the game's own
///     <c>narrate</c> endpoint and this class makes the ElevenLabs call. The voice is fixed here too, so a
///     caller cannot spend the account's credits on an arbitrary voice. The same key signs the narration
///     tokens, so every Lambda instance of a game agrees on them without any new infrastructure.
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
    ILogger<ElevenLabsTextToSpeechClient>? logger = null,
    Func<DateTimeOffset>? clock = null) : ITextToSpeechClient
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
    ///     a long room description cannot burn through the month's credits in a handful of requests. Longer
    ///     text is cut at a sentence boundary, or failing that a word boundary.
    /// </summary>
    public const int MaxCharacters = 1000;

    /// <summary>
    ///     Total audio the cache may hold. Bounded in bytes, not entries: one 1000-character clip is about
    ///     half a megabyte, so an entry count alone let the cache pin ~100 MB on a 512 MB Lambda.
    /// </summary>
    public const int MaxCachedBytes = 16 * 1024 * 1024;

    /// <summary>
    ///     How long to wait before looking for the key again after a lookup found none or failed. A missing
    ///     or briefly unreachable secret must not silence narration for the life of a warm Lambda, nor cost
    ///     a Secrets Manager call on every game turn.
    /// </summary>
    public static readonly TimeSpan KeyRetryInterval = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, NarrationAudio> _cache = new();
    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly SemaphoreSlim _keyLock = new(1, 1);
    private volatile string? _apiKey;
    private long _cachedBytes;
    private DateTimeOffset? _lastFailedLookup;

    public Task<NarrationAudio?> Synthesize(string text, CancellationToken cancellationToken = default) =>
        SynthesizeInVoice(text, voiceId, cancellationToken);

    public async Task<NarrationAudio?> SynthesizeInVoice(string text, string voiceId,
        CancellationToken cancellationToken = default)
    {
        var prepared = PrepareText(text);
        if (prepared.Length == 0)
            return null;

        // Keyed by voice too: Blather's "Twenty demerits!" and the narrator's must not share a clip.
        var cacheKey = $"{voiceId}\0{prepared}";
        if (_cache.TryGetValue(cacheKey, out var cached))
            return cached;

        var apiKey = await ResolveApiKey();
        if (apiKey is null)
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

            Remember(cacheKey, audio);
            return audio;
        }
        // Everything, not just HTTP failures: the interface promises a silent game, never a 500. A
        // narrower filter let a malformed key's FormatException escape on every request.
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "ElevenLabs text-to-speech request failed.");
            return null;
        }
    }

    public async Task<string?> CreateNarrationToken(string response, string? locationName)
    {
        var apiKey = await ResolveApiKey();
        return apiKey is null ? null : Base64Url(Sign(apiKey, response, locationName));
    }

    public async Task<bool> IsNarrationTokenValid(string response, string? locationName, string? token)
    {
        if (string.IsNullOrEmpty(token))
            return false;

        var apiKey = await ResolveApiKey();
        if (apiKey is null)
            return false;

        byte[] presented;
        try
        {
            presented = FromBase64Url(token);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(presented, Sign(apiKey, response, locationName));
    }

    /// <summary>
    ///     Normalises game output for speech: collapses whitespace (the engine pads with newlines and
    ///     indentation for the transcript) and caps the length at <see cref="MaxCharacters" />, cutting at
    ///     the last sentence end that fits - a '.', '!' or '?' followed by a space, so "2.5" is not one - or
    ///     failing that at the last space, so the voice never stops mid-word.
    /// </summary>
    public static string PrepareText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var collapsed = Whitespace().Replace(text, " ").Trim();
        if (collapsed.Length <= MaxCharacters)
            return collapsed;

        // A sentence end is judged against the full text, so one that falls exactly at the cut still counts.
        for (var i = MaxCharacters - 1; i > 0; i--)
            if (collapsed[i] is '.' or '!' or '?' && collapsed[i + 1] == ' ')
                return collapsed[..(i + 1)];

        var lastSpace = collapsed.LastIndexOf(' ', MaxCharacters);
        return lastSpace > 0 ? collapsed[..lastSpace] : collapsed[..MaxCharacters];
    }

    private void Remember(string text, NarrationAudio audio)
    {
        var size = audio.Audio.LongLength;
        if (Interlocked.Add(ref _cachedBytes, size) > MaxCachedBytes || !_cache.TryAdd(text, audio))
            Interlocked.Add(ref _cachedBytes, -size);
    }

    /// <summary>
    ///     The key, looked up once and then kept. A lookup that finds nothing or fails is not kept: it is
    ///     tried again after <see cref="KeyRetryInterval" />, so creating the secret, or a cold-start blip
    ///     passing, brings narration back without waiting for the container to be recycled.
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
                logger?.LogError(ex, "Could not resolve the ElevenLabs API key; narration is unavailable for now.");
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

    private static byte[] Sign(string apiKey, string response, string? locationName)
    {
        // Keyed off a derivation of the API key rather than the key itself, so the signing key is never
        // the credential, and separated by NUL so (response, location) pairs cannot be shifted into
        // one another.
        var signingKey = SHA256.HashData(Encoding.UTF8.GetBytes("zorkai-narration-token\0" + apiKey));
        return HMACSHA256.HashData(signingKey, Encoding.UTF8.GetBytes($"{response}\0{locationName}"));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string token)
    {
        var base64 = token.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '='));
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
