using System.Text.RegularExpressions;
using Model.AIGeneration;
using Model.Interface;

namespace GameEngine.StaticCommand.Implementation;

internal partial class ItProcessor : IStatefulProcessor
{
    private string? _lastInput;

    public ItProcessor()
    {
    }

    /// <summary>
    ///     Rebuilds an "it" clarification that was already asked on a previous turn but whose
    ///     answer arrives on a freshly reconstructed engine (issue #472). <paramref name="commandAwaitingNoun" />
    ///     is the original command the player is completing (e.g. "take it").
    ///     Leaving <see cref="Completed" />/<see cref="ContinueProcessing" /> at their false defaults puts
    ///     the processor back into the "armed, waiting for the noun" state.
    /// </summary>
    public ItProcessor(string commandAwaitingNoun)
    {
        _lastInput = commandAwaitingNoun;
    }

    public bool Completed { get; private set; }

    public bool ContinueProcessing { get; private set; }

    // This runs if, on the last pass, we could not determine what they meant by "it",
    // and so we asked for clarification and now they have provided the noun.
    public Task<string> Process(
        string? input,
        IContext context,
        IGenerationClient client,
        Runtime runtime
        )
    {
        if (string.IsNullOrEmpty(input))
        {
            Completed = true;
            return Task.FromResult(string.Empty);
        }

        if (string.IsNullOrEmpty(_lastInput))
        {
            Completed = true;
            return Task.FromResult(string.Empty);
        }

        Completed = true;
        ContinueProcessing = true;

        return Task.FromResult(It().Replace(_lastInput, input));
    }

    // This runs if they have used "it" and we can be certain what object they're
    // referring to, and so we go ahead and make the replacement and continue processing.
    public (bool, string) Check(string input, IContext context)
    {
        var lastNoun = context.LastNoun;

        if (!It().IsMatch(input))
        {
            Completed = true;
            return (false, input);
        }

        if (string.IsNullOrEmpty(lastNoun))
            return AskForClarification(input);

        Completed = true;
        return (false, It().Replace(input, lastNoun));
    }

    /// <summary>
    ///     Asks which object the command's "it" means because the pronoun resolver could not tell
    ///     (issue #612), rather than because there is no last noun: the same question, answered the same way.
    /// </summary>
    public (bool, string) AskWhich(string input) =>
        It().IsMatch(input) ? AskForClarification(input) : (false, input);

    private (bool, string) AskForClarification(string input)
    {
        _lastInput = input;
        Completed = false;
        ContinueProcessing = false;
        // This will trigger the "Process" method above to be called on their next input.
        return (true, "What item are you referring to?\n");
    }

    [GeneratedRegex(@"\bit\b", RegexOptions.IgnoreCase)]
    private static partial Regex It();
}
