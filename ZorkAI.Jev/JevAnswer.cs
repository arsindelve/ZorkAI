namespace ZorkAI.Jev;

/// <summary>
///     Jev's answer to one <see cref="JevQuestion" />. Only the fields for the question's type are set.
/// </summary>
/// <param name="Type">The question type the answer is for.</param>
/// <param name="Noul">For <c>noul</c>: the probability, 0 to 1, that the answer is yes.</param>
/// <param name="Choice">For <c>choice</c>: the chosen option's key.</param>
/// <param name="Confidence">For <c>choice</c>: Jev's probability for that option, 0 to 1.</param>
/// <param name="Probabilities">For <c>choice</c>, when Jev sends them: every option's probability.</param>
/// <param name="RawJson">The answer exactly as Jev sent it, for anything not modelled here.</param>
public sealed record JevAnswer(
    string Type,
    double? Noul,
    string? Choice,
    double? Confidence,
    IReadOnlyDictionary<string, double>? Probabilities,
    string RawJson);
