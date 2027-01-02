using Model.Interface;
using Model.Item;

namespace GameEngine.Turn;

/// <summary>
///     The live parser completes a noun from the room description, and can complete it into another object: with the gold
///     coffin in the trophy case, "put gold in case" comes back as putting the "gold coffin" there, although the player is
///     holding the pot of gold. When what they typed is the exact name of one object here, that is the one they meant.
/// </summary>
internal static class PlayersNoun
{
    public static IntentBase Restore(IntentBase intent, string? command, IContext context)
    {
        return intent switch
        {
            SimpleIntent { Noun: { } noun } simple => simple with { Noun = Restore(noun, command, context) },
            MultiNounIntent multi => multi with
            {
                NounOne = Restore(multi.NounOne, command, context),
                NounTwo = Restore(multi.NounTwo, command, context)
            },
            _ => intent
        };
    }

    private static string Restore(string noun, string? command, IContext context)
    {
        var commandWords = Words(command).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var words = Words(noun);
        var typed = words.TakeWhile(commandWords.Contains).ToList();
        if (typed.Count == 0 || typed.Count == words.Length)
            return noun;

        // Two objects by that name, and the parser's fuller noun is what tells them apart.
        var typedNoun = string.Join(' ', typed);
        var named = ItemsHere(context).Where(item => IsNamed(item, typedNoun)).Take(2).ToList();
        return named is [var item] && !IsNamed(item, noun) ? typedNoun : noun;
    }

    private static IEnumerable<IItem> ItemsHere(IContext context)
    {
        var room = (context.CurrentLocation as ICanContainItems)?.GetAllItemsRecursively ?? [];
        return room.Concat(context.GetAllItemsRecursively ?? []).Distinct()
            .Where(item => Repository.IsItemAccessible(item, context));
    }

    private static bool IsNamed(IItem item, string noun)
    {
        return item.NounsForMatching.Contains(noun, StringComparer.OrdinalIgnoreCase);
    }

    private static string[] Words(string? text)
    {
        return (text ?? "").Split([' ', ',', '.', '!', '?', '"'], StringSplitOptions.RemoveEmptyEntries);
    }
}
