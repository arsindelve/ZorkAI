namespace GameEngine.Turn;

/// <summary>Runs a system or global command, and keeps it waiting if it asked the player something.</summary>
internal sealed class GlobalCommandRunner(ITurnHost host, PendingQuestion pendingQuestion)
{
    public async Task<string> Run(GlobalCommandIntent intent, string? command)
    {
        var intentResponse = await intent.Command.Process(command, host.Context, host.GenerationClient,
            host.Runtime);
        if (intent.Command is StaticCommand.IStatefulProcessor { Completed: false } statefulProcessor)
            pendingQuestion.WaitFor(statefulProcessor);

        intentResponse += Environment.NewLine;
        return intentResponse;
    }
}
