using System.Diagnostics;
using GameEngine.IntentEngine;
using Model;
using Model.AIGeneration;
using Model.Interface;

namespace GameEngine.StaticCommand.Implementation;

/// <summary>
///     Takes the reply to "which one do you mean?" and turns it into the full command ("drop the brass lantern"), or
///     passes it on untouched when it is a new command. <paramref name="replyReader" /> decides; without it, or when it
///     has no answer, the words do.
/// </summary>
internal class DisambiguationProcessor(DisambiguationInteractionResult disambiguator, WhichOneReply? replyReader = null)
    : IStatefulProcessor
{
    public async Task<string> Process(string? input, IContext context, IGenerationClient client, Runtime runtime)
    {
        if (string.IsNullOrEmpty(input))
            return "";

        var choice = (replyReader is null ? null : await replyReader.Read(input, disambiguator)) ??
                     new WhichOneChoice(PickedByItsWords(input));

        var result = choice.Picked is null ? input : string.Format(disambiguator.ReplacementString, choice.Picked);
        Debug.WriteLine($"ComplexActionDisambiguationProcessor: {result}");
        return result;
    }

    private string? PickedByItsWords(string input)
    {
        var reply = input.ToLowerInvariant().Trim();

        // As in the original (zork1/gparser.zil:543), a reply with a verb of its own answers the question only when the
        // verb is the one it was about: "examine the brass lantern" must not drop it. A word that begins one of the
        // choices is that name, not a verb: "lower" for the lower door.
        var firstWord = reply.Split(' ')[0];
        var verbAskedAbout = disambiguator.ReplacementString.Split(' ')[0];
        if (Verbs.IsVerb(firstWord) && !Verbs.MeanTheSame(firstWord, verbAskedAbout) &&
            !disambiguator.PossibleResponses.Keys.Any(key => key.StartsWith(firstWord)))
            return null;

        // Replies are matched by SUBSTRING, so more than one key can hit at once: "the tan one" contains
        // both "tan" and "one", which are different buttons in Booth 2, and "round white button" contains
        // both "round" and "white" in the Machine Shop. Prefer the longest match, since that is the most
        // specific, and break ties on where the player mentioned it — their first mention is what they
        // meant. Both rules are properties of the reply, so the winner no longer depends on the order the
        // caller happened to list its choices in. That used to be the silent tie-breaker even though a
        // Dictionary promises no enumeration order, which meant re-sorting a caller's choices could
        // quietly change which button a player got.
        var match = disambiguator.PossibleResponses.Keys
            .Select(key => (key, index: reply.IndexOf(key, StringComparison.Ordinal)))
            .Where(candidate => candidate.index >= 0)
            .OrderByDescending(candidate => candidate.key.Length)
            .ThenBy(candidate => candidate.index)
            .Select(candidate => candidate.key)
            .FirstOrDefault();

        return match is null ? ByPlaceOrAll(reply) : disambiguator.PossibleResponses[match];
    }

    private static readonly string[][] Places = [["first", "former"], ["second"], ["third"], ["fourth"]];
    private static readonly string[] LastPlace = ["last", "latter"];
    private static readonly string[] AllOfThem = ["both", "all"];

    /// <summary>
    ///     A reply that names none of them by its words may name one by its place in the question ("the first one",
    ///     "the latter"), or ask for every one of them ("both"). The order is the order the question named them in,
    ///     which is what the player read.
    /// </summary>
    private string? ByPlaceOrAll(string reply)
    {
        var words = reply.Split([' ', ',', '.', '!'], StringSplitOptions.RemoveEmptyEntries);
        var inOrder = disambiguator.PossibleResponses.Values.Distinct()
            .Select(name => (name, at: disambiguator.InteractionMessage.IndexOf(name, StringComparison.OrdinalIgnoreCase)))
            .Where(one => one.at >= 0)
            .OrderBy(one => one.at)
            .Select(one => one.name)
            .ToList();
        if (inOrder.Count == 0)
            return null;

        if (words.Any(LastPlace.Contains))
            return inOrder[^1];

        var place = Array.FindIndex(Places, names => words.Any(names.Contains));
        if (place >= 0)
            return place < inOrder.Count ? inOrder[place] : null;

        if (!words.Any(AllOfThem.Contains))
            return null;

        var between = disambiguator.ReplacementString.Contains("the {0}") ? " and the " : " and ";
        return string.Join(between, inOrder);
    }

    public bool Completed => true;

    public bool ContinueProcessing => true;
}