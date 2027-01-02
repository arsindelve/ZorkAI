using CloudWatch.Model;
using GameEngine.Pronouns;

namespace GameEngine.Turn;

/// <summary>
///     Everything one sentence's turn knows as it passes through the steps. A new one is made for every sentence,
///     so nothing here leaks into the next turn.
/// </summary>
internal sealed class TurnState(string? typed)
{
    /// <summary>
    ///     What the player typed, or what stands in for it: the command "again" repeats, "examine X" for
    ///     "look at X", the command an answered question completes. Rooms that read raw text read this.
    /// </summary>
    public string? Typed { get; private set; } = typed;

    /// <summary>What the parser will be given: <see cref="Typed" /> with its pronouns replaced.</summary>
    public string? Command { get; set; } = typed;

    /// <summary>
    ///     A meta command (look, inventory, score) that must not advance the move count or the survival clock
    ///     (issue #354). Actors still act.
    /// </summary>
    public bool IsFreeCommand { get; set; }

    /// <summary>The global command or direction the input matched, worked out early and used at its own step.</summary>
    public IntentBase? EarlyGlobalIntent { get; set; }

    /// <summary>What the context had to say before the command ran (hunger, tiredness).</summary>
    public string? ContextPrepend { get; set; }

    /// <summary>This sentence's pronoun decision; null when Jev did not decide.</summary>
    public PronounOutcome? Pronouns { get; set; }

    /// <summary>The command says "them", which the game does not work out.</summary>
    public bool SaysThem { get; set; }

    // Turn-log diagnostics (issue #578). The intent shape stays null on the paths that never reach the parser;
    // the terminal path starts at Handled and is narrowed by whichever branch actually ends the turn.
    public string? ParsedIntent { get; set; }
    public TurnTerminalPath TerminalPath { get; set; } = TurnTerminalPath.Handled;

    /// <summary>Replaces the command as if the player had typed this instead.</summary>
    public void Rewrite(string? command)
    {
        Typed = command;
        Command = command;
    }
}
