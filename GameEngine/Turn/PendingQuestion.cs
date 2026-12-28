using GameEngine.IntentEngine;
using GameEngine.StaticCommand;
using GameEngine.StaticCommand.Implementation;

namespace GameEngine.Turn;

/// <summary>
///     The question the game is waiting on, if any: "which one do you mean?", "what item are you referring to?",
///     a save name, "do you really want to quit?". While one is waiting, the next input goes to it first.
/// </summary>
internal sealed class PendingQuestion(ITurnHost host, WhichOneReply? whichOneReply)
{
    private IStatefulProcessor? _waiting;

    public bool IsWaiting => _waiting is not null;

    public bool IsWhichOne => _waiting is DisambiguationProcessor;

    public string? Name => _waiting?.GetType().Name;

    /// <summary>A save, restore or quit that has asked something and not finished.</summary>
    public void WaitFor(IStatefulProcessor processor) => _waiting = processor;

    /// <summary>
    ///     Arms a pending "which one do you mean?" disambiguation and, crucially, mirrors the fields the answer
    ///     needs into a serializable descriptor on the context so the prompt survives the stateless per-request
    ///     save/restore boundary (issue #472). The live <see cref="DisambiguationProcessor" /> is never
    ///     serialized; the descriptor is what round-trips and lets <see cref="Rehydrate" /> rebuild it on the
    ///     next request.
    /// </summary>
    public void AskWhichOne(DisambiguationInteractionResult disambiguation)
    {
        _waiting = new DisambiguationProcessor(disambiguation, whichOneReply);
        host.Context.PendingDisambiguation = new PendingDisambiguation
        {
            Question = disambiguation.InteractionMessage,
            PossibleResponses = disambiguation.PossibleResponses,
            ReplacementString = disambiguation.ReplacementString
        };
    }

    /// <summary>
    ///     "What item are you referring to?" The command awaiting its noun is persisted so the question survives
    ///     the stateless save/restore boundary (issue #472).
    /// </summary>
    public void AskWhatItIs(ItProcessor itProcessor, string? commandAwaitingANoun)
    {
        _waiting = itProcessor;
        host.Context.PendingClarificationCommand = commandAwaitingANoun;
    }

    /// <summary>
    ///     Clears the waiting question together with the persisted descriptors that back the two prompts which
    ///     must survive the request boundary (issue #472). Clearing both unconditionally is safe: at most one
    ///     can be set at a time, and the save/quit/restore processors never set either.
    /// </summary>
    public void Clear()
    {
        _waiting = null;
        host.Context.PendingDisambiguation = null;
        host.Context.PendingClarificationCommand = null;
    }

    /// <summary>
    ///     Rebuilds the waiting question from whichever descriptor round-tripped on a restored context
    ///     (issue #472). The two are mutually exclusive, so disambiguation is simply checked first. Does nothing
    ///     when no prompt was pending.
    /// </summary>
    public void Rehydrate()
    {
        if (host.Context.PendingDisambiguation is { } pending)
        {
            _waiting = new DisambiguationProcessor(
                new DisambiguationInteractionResult(
                    pending.Question, pending.PossibleResponses, pending.ReplacementString), whichOneReply);
            return;
        }

        if (!string.IsNullOrEmpty(host.Context.PendingClarificationCommand))
            _waiting = new ItProcessor(host.Context.PendingClarificationCommand);
    }

    /// <summary>Gives the input to the waiting question. Call only when <see cref="IsWaiting" />.</summary>
    public async Task<Answer> Give(string? input)
    {
        var output = await _waiting!.Process(input, host.Context, host.GenerationClient, host.Runtime);

        // The processor is done; clear it, so we can go back to regular processing. One that is not done
        // keeps the next input too.
        if (!_waiting.Completed)
            return new Answer(output, false, false);

        var carryOn = _waiting.ContinueProcessing;
        Clear();
        return new Answer(output, true, carryOn);
    }

    /// <param name="Output">What the question's processor said: a reply to show, or a command to run.</param>
    /// <param name="Finished">The question is settled.</param>
    /// <param name="RunOutputAsCommand">Settled, and <paramref name="Output" /> is the command to carry on with.</param>
    internal sealed record Answer(string? Output, bool Finished, bool RunOutputAsCommand);
}
