namespace ZorkAI.Jev;

/// <summary>
///     Asks Jev, TypeSafe AI's decision model, typed questions about a piece of state. Use it wherever we
///     want a decision (yes/no, one of a list, a score) rather than generated text: it is far cheaper and
///     faster than a chat model, and its answer needs no parsing.
/// </summary>
public interface IJevClient
{
    /// <summary>
    ///     Asks every question in <paramref name="questions" /> about <paramref name="state" />, in one
    ///     request.
    /// </summary>
    /// <param name="feature">Names the caller in failure reports, e.g. <c>speaker-classifier</c>.</param>
    /// <param name="state">Anything that serializes to JSON: a string, or an object describing the situation.</param>
    /// <param name="questions">Keyed by names of the caller's choosing; answers come back under the same keys.</param>
    /// <param name="model">A Jev model id; null for <see cref="JevClient.DefaultModel" />.</param>
    /// <returns>
    ///     One answer per question key, or <c>null</c> when no decision is available: no API key, the call
    ///     failed, timed out or was cancelled, or an answer was missing. Never throws for those, because
    ///     every caller must have a non-Jev fallback.
    /// </returns>
    Task<IReadOnlyDictionary<string, JevAnswer>?> AskAsync(string feature, object state,
        IReadOnlyDictionary<string, JevQuestion> questions, string? model = null,
        CancellationToken cancellationToken = default);
}
