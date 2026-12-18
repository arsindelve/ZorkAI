namespace Model.AIGeneration.Requests;

public class CommandHasNoEffectOperationRequest : Request
{
    /// <param name="location">The room, as the narrator should see it.</param>
    /// <param name="command">What the player typed.</param>
    /// <param name="previousReply">
    ///     The game's reply to the turn before this one, if there was one. A "no" is usually an answer to
    ///     it (issue #609).
    /// </param>
    public CommandHasNoEffectOperationRequest(string location, string? command, string? previousReply = null)
    {
        // Issue #609: the reply-or-recall rule goes first, and the "no such object" rule is limited to
        // physical objects the player tries to use. It used to say "if the player references any object
        // of any kind not described in their location, say no such object can be found here", which also
        // caught a number, a tune, or a remark from two turns earlier, and came before anything else.
        UserMessage =
            $"The player is in this location: \"{location}\". " + LastReplySentence(previousReply) +
            $"They wrote \"{command}\". " + ReplyOrRecallRule + @"

            Otherwise, treat it as an action. If the player tries to use, take, or examine a physical object
                that is not described in their location, your response will indicate that no such object can be found here. If the player
                performs an action that is benign or adds to the atmosphere (like dancing or singing), describe it creatively. However, if the player attempts
                an action that could disrupt or change the state of the story (like going to sleep, breaking a window or attacking a character), gently steer them back by
                suggesting they change their mind. For example, you can say, ""You consider doing that, but then think better of it.""

            Here are some examples of how to handle different types of actions:

            1. Benign Action (Dancing):
            Player input: ""dance in the middle of the room""
            AI response: ""You dance in the middle of the room, feeling a sense of liberation. It's a small moment of joy in your journey.""

            2. Disruptive Action (Breaking a window):
            Player input: ""break the window""
            AI response: ""You consider breaking the window, but then think better of it. Maybe there's another way to solve this problem.""

            Please follow these guidelines when generating responses. " + NoInventionGuard + @" When you describe a
            benign or atmospheric action creatively (like dancing or singing), that creativity applies to tone and flavor only
            — never to introducing new concrete objects, characters, exits, or state. ";

        Temperature = DeflectionTemperature;
    }
}
