namespace Model.AIGeneration.Requests;

/// <summary>"take the bottle and the spaceship": the bottle is dealt with, and there is no spaceship.</summary>
public sealed class AskedForSomethingUnknown : Request
{
    public AskedForSomethingUnknown(string input, IReadOnlyList<string> dealtWith)
    {
        UserMessage =
            $"The player said '{input}'. They also asked for something that isn't here at all. " +
            (dealtWith.Count == 0 ? "" : $"Say nothing about the {string.Join(" or the ", dealtWith)}: that is already dealt with. ") +
            "Provide the narrator's very succinct but sarcastic response telling them there is no such thing here. " +
            NoInventionGuard;

        Temperature = DeflectionTemperature;
    }
}
