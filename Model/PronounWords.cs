using System.Text.RegularExpressions;

namespace Model;

/// <summary>
///     The words the game treats as pronouns. One list, so the pronoun resolvers cannot drift apart on which
///     words they look for.
/// </summary>
public static partial class PronounWords
{
    public static readonly IReadOnlySet<string> All =
        new HashSet<string> { "it", "them", "him", "her", "this", "that", "these", "those" };

    /// <summary>The word "it" on its own, in any case. "it's" counts; "item" does not.</summary>
    [GeneratedRegex(@"\bit\b", RegexOptions.IgnoreCase)]
    public static partial Regex It();

    public static bool SaysIt(string text) => It().IsMatch(text);
}
