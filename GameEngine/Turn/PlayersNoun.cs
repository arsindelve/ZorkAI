using Model.Interface;
using Model.Item;

namespace GameEngine.Turn;

/// <summary>
///     The live parser completes a noun from the room description, and can complete it into another object: with the gold
///     coffin in the trophy case, "put gold in case" comes back as putting the "gold coffin" there, although the player is
///     holding the pot of gold. When what they typed is the exact name of one object here, that is the one they meant.
///     <para>
///         The other way round: the words the parser added are taken off a noun before it gets here ("small slot" is
///         the "slot"), and an object can be known only by the longer name. "seat" names nothing in the spacetruck;
///         the parser's "pilot seat" does, so that is put back.
///     </para>
/// </summary>
internal static class PlayersNoun
{
    public static IntentBase Restore(IntentBase intent, string? command, IContext context)
    {
        return intent switch
        {
            SimpleIntent { Noun: { } noun } simple => simple with
            {
                Noun = Restore(noun, simple.NounAsParsed, command, context)
            },
            MultiNounIntent multi => multi with
            {
                NounOne = Restore(multi.NounOne, multi.NounOneAsParsed, command, context),
                NounTwo = Restore(multi.NounTwo, multi.NounTwoAsParsed, command, context)
            },
            _ => intent
        };
    }

    private static string Restore(string noun, string? asParsed, string? command, IContext context)
    {
        if (asParsed is not null)
        {
            var here = ItemsHere(context).ToList();
            if (!here.Any(item => IsNamed(item, noun)) && here.Any(item => IsNamed(item, asParsed)))
                return asParsed;
        }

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
