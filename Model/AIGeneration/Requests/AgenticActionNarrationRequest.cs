namespace Model.AIGeneration.Requests;

/// <summary>
///     Not sent to the narrator: records that the agentic fall-through narrator (issue #136) answered
///     an unhandled action on a held item, so leak recording and diagnostics see it like any other
///     narrator fall-through.
/// </summary>
public class AgenticActionNarrationRequest : Request
{
    public AgenticActionNarrationRequest(string playerInput)
    {
        UserMessage = playerInput;
    }
}
