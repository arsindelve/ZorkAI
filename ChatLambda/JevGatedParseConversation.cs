using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using ZorkAI.Jev;

namespace ChatLambda;

/// <summary>
///     Resolves fixed character phrases first, then puts Jev in front of the conversation classifier.
///     Jev answers "is this speech to a character?" in about 90 ms; only a confident <em>no</em> is acted on, and that skips the classifier (a Lambda or LLM
///     call of about a second) entirely. Everything else goes to <paramref name="inner" /> unchanged:
///     <list type="bullet">
///     <item>a likely <em>yes</em>, because only the inner classifier can write the line the character
///     hears (Jev writes no text), and it keeps the final say on whether the input is speech;</item>
///     <item>an unsure score between the thresholds;</item>
///     <item>no answer at all (no key, an error, a timeout), so the game behaves exactly as it did before.</item>
///     </list>
///     <para>
///     Measured on 472 real player inputs logged by the Floyd Lambda, on <see cref="Model" />: 92 scored
///     below <see cref="NotSpeechBelow" /> and skipped the classifier, none of them real speech; the lowest
///     score any real speech got was 0.61. The gate turned three of the classifier's mistakes into right
///     answers ("where is floyd", which it had rewritten as "Where are you?") and introduced none.
///     </para>
/// </summary>
/// <param name="inner">The existing classifier and rewriter: the Floyd Lambda, or the self-hosted one.</param>
/// <param name="jev">The shared Jev client.</param>
/// <param name="model">The Jev model; the threshold was measured on <see cref="Model" />.</param>
public sealed class JevGatedParseConversation(IParseConversation inner, IJevClient jev,
    string model = JevGatedParseConversation.Model) : IParseConversation
{
    public const string Feature = "conversation-gate";

    /// <summary>The model the threshold was measured on. Move it only after rerunning the Jev conversation tests.</summary>
    public const string Model = "jev-1.16.0";

    /// <summary>Jev's P(speech) below which the input is treated as not speech without asking the inner classifier.</summary>
    public const double NotSpeechBelow = 0.3;

    private const string QuestionKey = "is_speech";

    private static readonly JevQuestion IsSpeech = JevQuestion.Noul(
        "This is one line typed by the player of a text adventure game with characters in it, such as a " +
        "robot called Floyd, an alien called Blather and an ambassador. Is the player trying to say something " +
        "to one of the characters, or to get a character to do something by speaking to them?",
        "Words meant for a character: addressing one by name (\"floyd, wait here\"), telling or asking one " +
        "something (\"tell the robot I'm sorry\", \"ask the alien about his ship\"), saying, shouting or " +
        "whispering something to one, or a social act aimed at one with no words given (\"talk to floyd\", " +
        "\"greet blather\", \"insult the ambassador\").",
        "Anything the player does themselves, even to a character: physical actions (push, kick, hug, " +
        "follow, turn on, search), giving or showing an object, examining or looking. Also plain " +
        "game commands, questions or requests to the game itself (\"where is floyd\", \"tell me about this " +
        "room\"), and remarks about the player's own feelings or thoughts.");

    public ILogger Logger
    {
        get => inner.Logger;
        set => inner.Logger = value;
    }

    public async Task<(bool isConversational, string response)> ParseAsync(string input)
    {
        if (CharacterSpeech.Rewrite(input) is { } speech)
            return (true, speech);

        // Jev rejects third-person questions like "is Floyd ok?" (#628). Let the classifier
        // rewrite them for the named character, while keeping "where is Floyd" on the normal path.
        if (Regex.IsMatch(input, @"^\s*(?:(?:what|who|why|how)\s+)?(?:is|does|was|did)\s+",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return await inner.ParseAsync(input);

        var probability = await AskJev(input);

        if (probability is < NotSpeechBelow)
        {
            Logger.LogDebug("[CONVERSATION DEBUG] Jev P(speech)={Probability:0.00} for '{Input}': not speech, classifier skipped",
                probability, input);
            return (false, string.Empty);
        }

        Logger.LogDebug("[CONVERSATION DEBUG] Jev P(speech)={Probability} for '{Input}': asking the classifier",
            probability?.ToString("0.00") ?? "unavailable", input);
        return await inner.ParseAsync(input);
    }

    /// <summary>Jev's probability that <paramref name="input" /> is speech to a character, or null when Jev gave no answer.</summary>
    public async Task<double?> AskJev(string input)
    {
        var answers = await jev.AskAsync(Feature, new { player_input = input },
            new Dictionary<string, JevQuestion> { [QuestionKey] = IsSpeech }, model);

        return answers?[QuestionKey].Noul;
    }
}
