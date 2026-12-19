namespace Model.AIGeneration.Requests;

public abstract class Request
{
    /// <summary>
    /// Shared anti-hallucination guard for "negative"/deflection prompts (object-not-present,
    /// verb-has-no-effect, command-has-no-effect, can't-go-that-way). The narrator must stay
    /// inside the room state and not substitute or invent things that aren't there.
    /// </summary>
    /// <remarks>
    /// Issue #609: the last two sentences matter as much as the rest. Without them, "do not add new
    /// information" told the narrator not to repeat a number or a line the game had printed two turns
    /// earlier, and it denied them instead ("no such number can be found here"). Repeating the recent
    /// turns is allowed; treating something from an earlier turn as present in this room is not.
    /// </remarks>
    protected const string NoInventionGuard =
        "Do not invent, name, substitute, or describe any object, item, scenery, exit, or character " +
        "that is not already explicitly present in the location description above. Refer only to things " +
        "actually present, or keep it generic. Do not alter the state of the game or add new information. " +
        "Anything already said in the game's recent turns, by the player, by the game, or by you, is not new " +
        "information: you may repeat it or refer to it when the player answers it or asks about it. That " +
        "never makes something from an earlier turn present here now.";

    /// <summary>
    /// Issue #609: the rule that lets a no-effect prompt hear an answer or a question about the recent
    /// turns. It must come BEFORE the prompt's "treat this as an action" rules: when it came after them,
    /// or not at all, "no" to "It's not a very good limerick, is it?" was narrated as a word hanging in
    /// the air, and a question about the game's last reply was answered with "no such thing is here".
    /// </summary>
    protected const string ReplyOrRecallRule =
        "First decide whether this is a reply to the game rather than an action. If it answers a question " +
        "the game just asked (for example \"yes\" or \"no\", or one of the choices it offered), respond to it " +
        "as that answer, in the context of the question. If it asks about or refers to something from the " +
        "game's recent turns (anything the player typed, the game printed, or you said), answer from those " +
        "turns, and repeat it exactly when asked to. When it asks what the player did or said, answer with " +
        "the player's own words from those turns, not only the game's description of it. Never claim that " +
        "something in the recent turns did not happen or cannot be found. ";

    /// <summary>
    /// Low creativity for deflection responses, so they don't embellish with invented detail.
    /// Normal narration keeps the higher default (<see cref="Temperature"/>).
    /// </summary>
    protected const float DeflectionTemperature = 0.4f;

    public virtual string? UserMessage { get; protected init; }

    public float Temperature { get; set; } = 0.8f;

    /// <summary>
    /// Puts the game's previous reply right beside the player's input (issue #609), so a bare "yes" or
    /// "no" has its question next to it rather than only somewhere in the history message. Empty when
    /// there was no previous reply, e.g. on the first turn.
    /// </summary>
    protected static string LastReplySentence(string? previousReply)
    {
        return string.IsNullOrWhiteSpace(previousReply)
            ? string.Empty
            : $"The game's last reply, just before this input, was: \"{previousReply.Trim()}\". ";
    }
}
