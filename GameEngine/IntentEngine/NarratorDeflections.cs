using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Interface;

namespace GameEngine.IntentEngine;

/// <summary>What the narrator says when a command does nothing. One place, so every path gives it the same facts.</summary>
internal static class NarratorDeflections
{
    /// <summary>
    ///     The command had no effect. The previous reply goes in beside the input (issue #609): a bare "no" lands
    ///     here, and it is usually an answer to a question that reply asked.
    /// </summary>
    public static async Task<string> NothingHappened(string input, IGenerationClient generationClient,
        IContext context)
    {
        var request = new CommandHasNoEffectOperationRequest(
            context.CurrentLocation.GetDescriptionForGeneration(context), input, context.LastResponse);
        return await generationClient.GenerateNarration(request, context.SystemPromptAddendum) + Environment.NewLine;
    }
}
