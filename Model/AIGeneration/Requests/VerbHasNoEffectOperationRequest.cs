namespace Model.AIGeneration.Requests;

public class VerbHasNoEffectOperationRequest : Request
{
    /// <param name="location">The room, as the narrator should see it.</param>
    /// <param name="noun">The object here that the verb landed on.</param>
    /// <param name="verb">The parsed verb.</param>
    /// <param name="playerInput">What the player actually typed, when known.</param>
    /// <param name="previousReply">The game's reply to the turn before this one, if there was one.</param>
    public VerbHasNoEffectOperationRequest(string location, string? noun, string verb,
        string? playerInput = null, string? previousReply = null)
    {
        var action = $"{verb} the {noun}";

        // Issue #609: "no, it's terrible" to the Brig limerick was parsed as a verb on the graffiti, and
        // this prompt - which only knew "<verb> the graffiti" - had the player decide not to bother. When
        // the player's own words are known, the narrator gets them and the last reply, and may take them
        // as an answer before falling back to "that does nothing".
        if (string.IsNullOrWhiteSpace(playerInput))
            UserMessage =
                $"The player is in this location: \"{location}\". " +
                $"They wrote \"{action}\", and while there is a \"{noun}\" here, " +
                $"that action has no effect on the story. Provide the narrator's response " +
                $"indicating that their action is silly or pointless and so they change their mind and don't bother. " +
                // Anti-hallucination guard: don't embellish the deflection with new objects/characters.
                NoInventionGuard;
        else
            UserMessage =
                $"The player is in this location: \"{location}\". " + LastReplySentence(previousReply) +
                $"They wrote \"{playerInput.Trim()}\". " + ReplyOrRecallRule +
                $"Otherwise, the game read it as \"{action}\", and while there is a \"{noun}\" here, " +
                $"that action has no effect on the story. Provide the narrator's response " +
                $"indicating that their action is silly or pointless and so they change their mind and don't bother. " +
                NoInventionGuard;

        Temperature = DeflectionTemperature;
    }
}
