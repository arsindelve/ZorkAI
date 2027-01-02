using Microsoft.Extensions.Logging;

namespace GameEngine.Turn;

/// <summary>Is the player talking to someone? If so the character answers, and that is the turn.</summary>
internal sealed class ConversationStep(ITurnHost host, ConversationHandler conversationHandler) : ITurnStep
{
    public async Task<TurnResult?> Run(TurnState turn)
    {
        host.Logger?.LogDebug($"[GAME ENGINE DEBUG] About to check for conversation with input: '{turn.Command}'");
        var conversation = await conversationHandler.CheckForConversation(turn.Command!, host.Context);
        if (conversation is null)
        {
            host.Logger?.LogDebug("[GAME ENGINE DEBUG] No conversation detected, continuing with normal processing");
            return null;
        }

        host.Logger?.LogDebug($"[GAME ENGINE DEBUG] Conversation detected, returning response: '{conversation}'");
        return TurnResult.Turn(conversation);
    }
}
