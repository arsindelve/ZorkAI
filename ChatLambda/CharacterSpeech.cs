using System.Text.RegularExpressions;

namespace ChatLambda;

internal static class CharacterSpeech
{
    private const string Character = @"(?:the )?(?:floyd|robot|(?:ensign )?blather|alien|(?:alien )?ambassador)";
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // The cloud classifier can reject these commands and a local model can echo them as speech.
    // Match the whole line so a topic or explicit dialogue is never replaced with a greeting.
    public static string? Rewrite(string input)
    {
        var line = Regex.Replace(input.Trim(), @"\s+", " ");
        if (Regex.IsMatch(line, @"^what is " + Character + @" doing\??$", Options))
            return "What are you doing?";

        var action = Regex.Match(line, @"^(talk to|speak with|speak to|greet|insult) " + Character + @"[.!?]?$", Options);
        if (!action.Success)
            return null;

        return action.Groups[1].Value.Equals("insult", StringComparison.OrdinalIgnoreCase)
            ? "You idiot!"
            : "Hello!";
    }

    // Without Jev the local model can turn "follow Floyd" into the opposite command, "follow me".
    public static bool IsPlayerAction(string input) =>
        Regex.IsMatch(input.Trim(), @"^(?:kick|push|turn on|follow|(?:give|show) [\w' -]+ to) " + Character + @"[.!]?$",
            Options);
}
