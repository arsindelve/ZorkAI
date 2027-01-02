using System.Collections.Concurrent;
using System.Reflection;
using System.Text.RegularExpressions;
using Model.Item;

namespace GameEngine.Item;

/// <summary>
///     The name that says which object this is. An item is known by its first noun, and a game can have several items
///     with the same one: two batteries, two knives, an ID card and six access cards that all answer to "card". Named
///     by that noun, the game lists "battery: Dropped" twice, tells the decision model about two "batteries" it cannot
///     tell apart, and remembers the last battery handled as whichever comes first.
///     <para>
///         So when another kind of item answers to the first noun too, the name is the first of the item's nouns that
///         only it answers to and that still says what it is ("old battery", "id card"), or else the first that only
///         it answers to. An item with no noun of its own keeps its first noun.
///     </para>
/// </summary>
public static class OwnName
{
    // How many kinds of item in one game answer to each noun.
    private static readonly ConcurrentDictionary<Assembly, Lazy<IReadOnlyDictionary<string, int>>> Games = new();

    public static string Of(ItemBase item)
    {
        var nouns = item.NounsForMatching;
        var first = nouns.First();
        var answering = Games.GetOrAdd(item.GetType().Assembly,
            game => new Lazy<IReadOnlyDictionary<string, int>>(() => CountNouns(game))).Value;

        if (!IsShared(first))
            return first;

        var own = nouns.Where(noun => !IsShared(noun)).ToList();
        return own.FirstOrDefault(noun => Regex.IsMatch(noun, $@"\b{Regex.Escape(first)}\b", RegexOptions.IgnoreCase))
               ?? own.FirstOrDefault()
               ?? first;

        bool IsShared(string noun) => answering.GetValueOrDefault(Key(noun)) > 1;
    }

    /// <summary>
    ///     The noun to use for the item in a command: its name when the game accepts that as a noun (a name can be
    ///     written out by hand: "Cyclops"), else its first noun.
    /// </summary>
    public static string NounFor(IItem item) =>
        item.NounsForMatching.FirstOrDefault(noun => noun.Equals(item.Name, StringComparison.OrdinalIgnoreCase))
        ?? item.NounsForMatching.FirstOrDefault()
        ?? item.Name;

    private static IReadOnlyDictionary<string, int> CountNouns(Assembly game) =>
        game.GetTypes()
            .Where(type => type is { IsClass: true, IsGenericType: false, IsAbstract: false } &&
                           type.IsSubclassOf(typeof(ItemBase)) && type.GetConstructor(Type.EmptyTypes) is not null)
            .Select(type => (ItemBase)Activator.CreateInstance(type)!)
            .SelectMany(item => item.NounsForMatching.Concat(item.NounsForPreciseMatching).Select(Key).Distinct())
            .GroupBy(noun => noun)
            .ToDictionary(kinds => kinds.Key, kinds => kinds.Count());

    private static string Key(string noun) => noun.ToLowerInvariant().Trim();
}
