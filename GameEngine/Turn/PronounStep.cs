using System.Text.RegularExpressions;
using GameEngine.IntentEngine;
using GameEngine.Pronouns;
using GameEngine.StaticCommand.Implementation;
using Microsoft.Extensions.Logging;
using Model.Interface;
using Model.Location;
using Model.Movement;

namespace GameEngine.Turn;

/// <summary>
///     Replaces pronouns with what they stand for, before anything parses the command: Jev first (issue #612),
///     the GPT resolver when Jev has no answer. Then records the command as the last input, resolved, so the next
///     turn's pronouns have a real noun to point at.
///     <para>
///         "them" is not worked out at all; the turn says so later, once it is clear the player is not talking
///         to someone (<see cref="UnclearPronounStep" />).
///     </para>
/// </summary>
internal sealed class PronounStep(ITurnHost host, ScopedPronounResolver? scopedPronouns) : ITurnStep
{
    public async Task<TurnResult?> Run(TurnState turn)
    {
        var context = host.Context;

        // Resolve pronouns from recent player input and game response (BEFORE ItProcessor), UNLESS a
        // just-completed move left the deterministic engine holding a still-carried antecedent for
        // this pronoun. After a move, LastInput is the movement command ("north") and LastResponse is
        // the destination room's description, so the AI resolver would re-bind "it" to a noun
        // in the NEW room and lose the carried-item antecedent that MoveEngine deliberately preserved
        // across the move (issues #248 / #275). In that case we defer to the deterministic ItProcessor
        // later, which resolves the pronoun from the preserved LastNoun.
        // A move that did not go through MoveEngine (a room's own script, e.g. praying at the altar) has
        // not forgotten what was left behind, so do it here for every move (issue #248).
        if (LastCommandChangedRoom(context))
            ForgetAntecedentsLeftBehind(context);

        turn.SaysThem = PronounSlots.Find(turn.Command!).Any(pronoun => pronoun.Word == "them");

        if (!turn.SaysThem && !MoveJustClobberedPronounContext(turn.Command!, context))
        {
            // Jev first (issue #612). Its decision stands even when it leaves a word as typed: "I knew it" must not
            // become "I knew leaflet" further down.
            turn.Pronouns = await ResolvePronounsInScope(turn.Command!);
            if (turn.Pronouns is not null)
            {
                turn.Command = turn.Pronouns.Command;
            }
            // No Jev client, or Jev gave no answer: the GPT resolver, as before.
            else if (!string.IsNullOrEmpty(context.LastInput) || !string.IsNullOrEmpty(context.LastResponse))
            {
                var resolved =
                    await host.Parser.ResolvePronounsAsync(turn.Command!, context.LastInput, context.LastResponse);
                if (resolved != null && !resolved.Equals(turn.Command, StringComparison.OrdinalIgnoreCase)
                    && !ResolverConflatedSingularItWithASet(turn.Command!, resolved))
                {
                    turn.Command = resolved;
                }
            }
        }

        // Track player input for pronoun resolution (AFTER resolution, so next command can use this as context)
        // Store the RESOLVED input so subsequent pronoun resolution has the actual noun, not the pronoun
        // Record where this command started, so later turns can tell whether the player has moved since
        // (see MoveJustClobberedPronounContext). System commands return before this, and free commands
        // (look, inventory, score) skip it, so neither makes the engine forget a move: after "look" the
        // resolver's context is just as clobbered as right after the move itself.
        if (!string.IsNullOrWhiteSpace(turn.Command))
        {
            context.LastInput = turn.Command;
            if (!turn.IsFreeCommand)
                context.LastInputLocationKey = LocationKey(context.CurrentLocation);
        }

        return null;
    }

    /// <summary>
    ///     Asks Jev what each pronoun in the command stands for, out of what the player can reach here. Null when
    ///     there is no Jev client, no pronoun, or no answer from Jev; then the GPT resolver runs instead.
    /// </summary>
    private async Task<PronounOutcome?> ResolvePronounsInScope(string input)
    {
        if (scopedPronouns is null || PronounSlots.Find(input).Count == 0)
            return null;

        var query = PronounScope.Build(input, host.Context);
        var answers = await scopedPronouns.ResolveAsync(query);
        if (answers is null)
            return null;

        var outcome = PronounOutcome.From(query, answers);
        host.Logger?.LogDebug("Jev pronouns: '{Input}' -> '{Command}' ({Handling}): {Answers}", input, outcome.Command,
            outcome.Handling, string.Join("; ", answers.Select(a => $"{a.Value} ({a.Why})")));
        return outcome;
    }

    /// <summary>
    ///     True when the immediately preceding command was a movement and the player's current command
    ///     uses "it" with a still-carried antecedent that <see cref="MoveEngine" /> preserved
    ///     across that move (issue #248). When this holds we must NOT run the AI pronoun resolver: right
    ///     after a move its only context is the movement command (LastInput) and the destination room's
    ///     description (LastResponse), so it re-binds the pronoun to a noun in the NEW room and the
    ///     carried-item antecedent is lost (issue #275 — "the invisible gangway"). The deterministic
    ///     <see cref="ItProcessor" /> downstream resolves the pronoun from LastNoun instead.
    ///
    ///     The check is deliberately scoped to the post-move case so the AI resolver keeps its value for
    ///     every other turn — semantic rewrites like "put it on" -> "wear X", resolving from response
    ///     narration, the other pronouns (him/her/that/...), and so on.
    /// </summary>
    private static bool MoveJustClobberedPronounContext(string input, IContext context)
    {
        // "the move is the trigger": only defer to the preserved antecedent when the previous command
        // (now sitting in LastInput) was itself a movement. Any non-move command refreshes LastInput
        // with a real noun phrase, which is exactly what the AI resolver needs to work correctly.
        // Decide from state, not phrasing: a move by name or through something ("go to the kitchen",
        // "climb through the window") is not a compass direction, but it clobbers the resolver's
        // context just the same. The direction check stays for a refused compass move, which leaves
        // the player in place but still hands the resolver nothing but "north".
        if (!LastCommandChangedRoom(context) && !DirectionParser.IsDirection(context.LastInput, out _))
            return false;

        // Only "it" is resolved deterministically from LastNoun; for any other
        // pronoun (him, her, that, ...) the AI resolver is the only thing that can help, so let it run.
        if (PronounWords.SaysIt(input))
            return !string.IsNullOrEmpty(context.LastNoun) &&
                   context.HasMatchingNoun(context.LastNoun).HasItem;

        return false;
    }

    /// <summary>
    ///     A room's identity for <see cref="IContext.LastInputLocationKey" />. The type, not the display
    ///     name: different rooms can share a name (Zork's three "Frigid River" rooms, two "Mirror Room"s).
    /// </summary>
    private static string LocationKey(ILocation location) => location.GetType().FullName ?? location.Name;

    /// <summary>True when the player is in a different room from where the last real command started.</summary>
    private static bool LastCommandChangedRoom(IContext context) =>
        context.LastInputLocationKey is not null
        && context.LastInputLocationKey != LocationKey(context.CurrentLocation);

    /// <summary>
    ///     After a move, "it" may only point at things the player still carries or can reach here.
    ///     MoveEngine does this for the moves it makes; this covers the rest (room scripts, sub-locations).
    /// </summary>
    private static void ForgetAntecedentsLeftBehind(IContext context)
    {
        bool StillReachable(string? noun) =>
            context.HasMatchingNoun(noun).HasItem || Repository.GetItemInScope(noun, context) is not null;

        if (!string.IsNullOrEmpty(context.LastNoun) && !StillReachable(context.LastNoun))
            context.LastNoun = "";
    }

    /// <summary>
    ///     True when the AI pronoun resolver rewrote a SINGULAR "it" into a multi-object noun phrase,
    ///     e.g. "drop it" -&gt; "drop rope and knife" (issue #341). This happens after a multi-object
    ///     action like "take all": the resolver's only context is the previous command/response naming
    ///     every object that was handled, so it conflates "it" with the whole set instead of the one
    ///     object the player actually meant. When this fires,
    ///     the rewrite is discarded and the deterministic <see cref="ItProcessor" /> downstream resolves
    ///     "it" from the single last-handled antecedent instead.
    /// </summary>
    private static bool ResolverConflatedSingularItWithASet(string original, string resolved)
    {
        if (!PronounWords.SaysIt(original))
            return false;

        // A correct singular rewrite swaps "it" for exactly one noun phrase. A rewrite that introduces
        // a conjunction the original didn't already have means the resolver named more than one object.
        return Regex.IsMatch(resolved, @"\band\b", RegexOptions.IgnoreCase)
               && !Regex.IsMatch(original, @"\band\b", RegexOptions.IgnoreCase);
    }
}
