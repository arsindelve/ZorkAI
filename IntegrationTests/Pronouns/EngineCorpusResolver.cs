using GameEngine.Pronouns;
using ZorkAI.Jev;

namespace IntegrationTests.Pronouns;

/// <summary>
///     The engine's <see cref="ScopedPronounResolver" />, given each corpus case's candidates instead of the live game's
///     scope: what is measured is the decision, not the scope (<see cref="PronounScope" /> builds that in play).
/// </summary>
public sealed class EngineCorpusResolver(IJevClient jev) : IPronounCorpusResolver
{
    private readonly ScopedPronounResolver _resolver = new(jev, "pronoun-corpus");

    public string Name => _resolver.Name;

    public async Task<IReadOnlyList<SlotResolution>> ResolveAsync(PronounCase c, CancellationToken cancellationToken)
    {
        var query = new PronounQuery(c.Command, c.PreviousCommand, c.PreviousResponse, c.Candidates, c.LastActedOn);

        // In play no answer means the engine falls back to the GPT resolver; here it is scored as leaving every word.
        return await _resolver.ResolveAsync(query, cancellationToken) ??
               PronounSlots.Find(c.Command).Select(_ => SlotResolution.Leave("no answer from Jev")).ToList();
    }
}
