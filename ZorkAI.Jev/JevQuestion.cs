namespace ZorkAI.Jev;

/// <summary>
///     One typed question for Jev. Jev writes no prose: every answer is one of the shapes below, with a
///     probability, so the caller never parses free text. Build questions with the factory methods.
/// </summary>
/// <param name="Type">Jev's question type: <c>noul</c>, <c>choice</c> or <c>score</c>.</param>
/// <param name="Instructions">What to decide, in plain words.</param>
/// <param name="Criteria">
///     The answer space, serialized as given: for <c>noul</c> a <c>true</c>/<c>false</c> map, for
///     <c>choice</c> a map from each option to its description, for <c>score</c> an ordered list.
/// </param>
public sealed record JevQuestion(string Type, string Instructions, object Criteria)
{
    /// <summary>A yes/no question. The answer's <see cref="JevAnswer.Noul" /> is P(yes).</summary>
    public static JevQuestion Noul(string instructions, string whenTrue, string whenFalse) =>
        new("noul", instructions, new Dictionary<string, string> { ["true"] = whenTrue, ["false"] = whenFalse });

    /// <summary>
    ///     Pick exactly one of <paramref name="options" /> (option key to its description). The answer's
    ///     <see cref="JevAnswer.Choice" /> is one of the keys. Jev always picks something, so include a
    ///     "none" option when none may apply.
    /// </summary>
    public static JevQuestion Choice(string instructions, IReadOnlyDictionary<string, string> options)
    {
        if (options.Count < 2)
            throw new ArgumentException("A choice needs at least two options.", nameof(options));

        return new JevQuestion("choice", instructions, new Dictionary<string, string>(options));
    }

    /// <summary>
    ///     Place the state on an ordered scale, lowest first. Nothing reads a score answer yet, so its
    ///     fields are not modelled: read them from <see cref="JevAnswer.RawJson" />.
    /// </summary>
    public static JevQuestion Score(string instructions, IReadOnlyList<string> scaleLowestFirst) =>
        new("score", instructions, scaleLowestFirst.ToArray());
}
