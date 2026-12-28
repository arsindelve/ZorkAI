using GameEngine.Pronouns;
using GameEngine.StaticCommand.Implementation;

namespace GameEngine.Turn;

/// <summary>
///     The command is for the parser, so a pronoun nobody could settle has to be dealt with now: "them" is
///     refused, an unclear word is asked about or reported, and a plain "it" gets the last noun. This comes
///     after the conversation step on purpose: "floyd, tell me about them" is speech, not a command to refuse.
///     None of these replies counts as a turn.
/// </summary>
internal sealed class UnclearPronounStep(ITurnHost host, ItProcessor itProcessor, PendingQuestion pendingQuestion)
    : ITurnStep
{
    public Task<TurnResult?> Run(TurnState turn) => Task.FromResult(Settle(turn));

    private TurnResult? Settle(TurnState turn)
    {
        if (turn.SaysThem)
            return TurnResult.NotATurn(PronounOutcome.Specify("them"));

        // if the user referenced an object using "it", let's see if we can handle that. When Jev decided the
        // pronouns, its decision replaces ItProcessor's last-noun substitution: settled means leave the command
        // alone, and an unclear word is asked about (one pronoun) or reported (two or more).
        if (turn.Pronouns?.Handling == PronounHandling.DontKnow)
            return TurnResult.NotATurn(turn.Pronouns.DontKnowMessage);

        var (requiresClarification, replacedInput) = turn.Pronouns?.Handling switch
        {
            PronounHandling.Settled => (false, turn.Command!),
            PronounHandling.AskWhich => itProcessor.AskWhich(turn.Command!),
            _ => itProcessor.Check(turn.Command!, host.Context)
        };

        if (requiresClarification)
        {
            // turn.Command is exactly what ItProcessor just stashed as the command to complete once the noun
            // arrives.
            pendingQuestion.AskWhatItIs(itProcessor, turn.Command);
            return TurnResult.NotATurn(replacedInput);
        }

        // Replace the "it" with the correct noun, if applicable.
        turn.Command = replacedInput;
        return null;
    }
}
