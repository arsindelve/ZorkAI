using System.Text.Json;
using GameEngine.Web;
using Planetfall_Lambda;

namespace IntegrationTests;

/// <summary>
///     Live check of who gets which voice, against Jev, on every quoted phrase in Planetfall's authored
///     text (labelled by hand) plus a few lines in the style of Blather's and the Ambassador's prompts.
///     <para>
///     The rule it guards, from the game's owner: a quote is voiced by a character only when it is
///     clearly theirs; everything else is the narrator, always. So it fails on any quote given to the
///     wrong voice, and only reports how many of the characters' own lines were caught - a missed line
///     is read by the narrator, which is acceptable; a wrong voice is not.
///     </para>
///     Needs <c>TYPESAFE_API_KEY</c>. Run it after changing the classifier's question, the confidence
///     threshold, the character descriptions, or the Jev model.
/// </summary>
[TestFixture]
[Explicit("Calls Jev - needs TYPESAFE_API_KEY")]
public class CharacterVoiceTests
{
    private record LabelledQuote(string Source, string Passage, string Quote, string Speaker);

    [Test]
    public async Task NoQuote_Should_GoToTheWrongVoice()
    {
        var key = Environment.GetEnvironmentVariable(JevSpeakerClassifier.ApiKeyEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"Set {JevSpeakerClassifier.ApiKeyEnvironmentVariable} to run this.");

        var quotes = JsonSerializer.Deserialize<List<LabelledQuote>>(
            await File.ReadAllTextAsync(Path.Combine(TestContext.CurrentContext.TestDirectory, "Data",
                "character-voice-quotes.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        var voices = new CharacterVoices(Startup.CharacterVoiceCast,
            new JevSpeakerClassifier(new HttpClient(), () => Task.FromResult<string?>(key)),
            // Generous here: this measures the decisions, not the network.
            classifierTimeout: TimeSpan.FromSeconds(30));
        var speakerOf = Startup.CharacterVoiceCast.ToDictionary(c => c.VoiceId, c => c.Key);

        var wrong = new List<string>();
        var caught = 0;
        var characterLines = quotes.Count(q => q.Speaker != "none");

        foreach (var quote in quotes)
        {
            var segments = await voices.Split(quote.Passage);
            var voiced = segments.FirstOrDefault(s => s.VoiceId is not null && s.Text.Contains(quote.Quote.Trim()));
            var heard = voiced is null ? "none" : speakerOf[voiced.VoiceId!];

            if (heard == quote.Speaker && heard != "none")
                caught++;
            else if (heard != "none")
                wrong.Add($"{quote.Source}: \"{quote.Quote}\" voiced as {heard}, should be {quote.Speaker}");
        }

        Console.WriteLine($"EVAL character voices: {caught}/{characterLines} character lines in their own voice, " +
                          $"{wrong.Count} in the wrong voice, {quotes.Count} quotes in all.");
        wrong.Should().BeEmpty("a quote that is not clearly a character's must be read by the narrator");
    }
}
