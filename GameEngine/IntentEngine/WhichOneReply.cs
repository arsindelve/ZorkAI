using Model.Interaction;
using Model.Movement;
using ZorkAI.Jev;

namespace GameEngine.IntentEngine;

/// <summary>What a reply to "Do you mean the X or the Y?" says.</summary>
/// <param name="Picked">The one it picks, or null when it picks none and is a command to be read as any other.</param>
public sealed record WhichOneChoice(string? Picked);

/// <summary>
///     Reads the player's reply to "Do you mean the brass lantern or the burned-out lantern?" by asking Jev two things at
///     once: which one it names, and whether it is a different command ("examine the brass lantern") rather than an
///     answer. Both are needed: that one names the brass lantern, and still must not drop it.
///     Returns null when Jev gives no answer.
/// </summary>
public sealed class WhichOneReply(IJevClient jev)
{
    public const string Feature = "which-one-reply";

    /// <summary>The model the questions were measured on. Move it only after rerunning the Jev reply tests.</summary>
    public const string Model = "jev-1.16.0";

    private const double YesAtOrAbove = 0.5;
    private const string DoesNotSay = "does_not_say";

    public async Task<WhichOneChoice?> Read(string reply, DisambiguationInteractionResult question)
    {
        // "drop {0}" or "press the {0}": what the player was asking to do.
        var action = question.ReplacementString.Replace("the {0}", "").Replace("{0}", "").Trim();

        var options = question.PossibleResponses
            .GroupBy(response => response.Value, response => response.Key)
            .ToDictionary(one => one.Key, one => Describe(one.Key, one.Except([one.Key]).ToList()));
        options[DoesNotSay] = "Neither one in particular: the reply uses only words that fit more than one of them, asks " +
                              "for several, or is not about them.";

        var answers = await jev.AskAsync(Feature,
            new
            {
                question = question.InteractionMessage, player_was_asking_to = action, reply,
                reply_alone_means = WhatTheReplyMeansByItself(reply)
            },
            new Dictionary<string, JevQuestion>
            {
                ["which"] = JevQuestion.Choice("Which one does the player's reply name?", options),
                ["other"] = JevQuestion.Noul(
                    $"The player wanted to {action} something, and the game asked: \"{question.InteractionMessage}\" " +
                    "Is the reply a different command, rather than an answer to that question?",
                    $"Yes: it tells the game to do something other than {action}, such as going somewhere, looking, or " +
                    "using, giving, examining or putting one of these objects somewhere. A reply that is a command " +
                    "by itself (reply_alone_means says which) and names neither object is that command.",
                    $"No: it only says which one, alone or in a sentence that repeats the wish to {action} it, in the " +
                    "same or similar words.")
            }, Model);
        if (answers is null)
            return null;

        var isAnotherCommand = answers["other"].Noul >= YesAtOrAbove;
        var named = answers["which"].Choice;
        return new WhichOneChoice(isAnotherCommand || named == DoesNotSay ? null : named);
    }

    /// <summary>
    ///     What the reply is when typed at the game with no question pending: "n" is the command to go north. Jev
    ///     cannot know the game's abbreviations, and read "n" as the start of "nasty".
    /// </summary>
    private static string? WhatTheReplyMeansByItself(string reply) =>
        DirectionParser.IsDirection(reply, out var direction) ? $"go {DirectionName(direction)}" : null;

    private static string DirectionName(Direction direction) => direction switch
    {
        Direction.N => "north", Direction.S => "south", Direction.E => "east", Direction.W => "west",
        Direction.NE => "northeast", Direction.NW => "northwest", Direction.SE => "southeast",
        Direction.SW => "southwest",
        _ => direction.ToString().ToLowerInvariant()
    };

    private static string Describe(string name, IReadOnlyList<string> alsoCalled) =>
        alsoCalled.Count == 0 ? $"The {name}." : $"The {name} (also called {string.Join(", ", alsoCalled)}).";
}
