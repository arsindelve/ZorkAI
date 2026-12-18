using ZorkAI.Jev;

namespace IntegrationTests;

/// <summary>
///     Calls the real Jev API, to prove <see cref="JevClient" /> still matches its request and response
///     shapes and that the pinned model still answers. Needs <c>TYPESAFE_API_KEY</c>; skipped without it.
/// </summary>
[TestFixture]
[Explicit("Calls the TypeSafe Jev API; needs TYPESAFE_API_KEY")]
public class JevClientTests
{
    private static JevClient Client()
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set.");

        return new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }, () => Task.FromResult(key));
    }

    [Test]
    public async Task AnswersANoulAndAChoice_InOneCall()
    {
        var answers = await Client().AskAsync("integration-test",
            new { input = "floyd, tell me a story" },
            new Dictionary<string, JevQuestion>
            {
                ["is_speech"] = JevQuestion.Noul(
                    "Is the player's input words said to a character?",
                    "The input is words addressed to a named character.",
                    "The input is a physical action or a command to the game."),
                ["addressee"] = JevQuestion.Choice("Who is the input addressed to?",
                    new Dictionary<string, string>
                    {
                        ["floyd"] = "Floyd, the robot",
                        ["blather"] = "Ensign Blather",
                        ["none"] = "Nobody"
                    })
            });

        Assert.That(answers, Is.Not.Null, "Jev gave no answer: check the key, the model id and the logs");
        Console.WriteLine(answers!["is_speech"].RawJson);
        Console.WriteLine(answers["addressee"].RawJson);

        Assert.That(answers["is_speech"].Noul, Is.GreaterThan(0.5));
        Assert.That(answers["addressee"].Choice, Is.EqualTo("floyd"));
        Assert.That(answers["addressee"].Confidence, Is.InRange(0.0, 1.0));
    }
}
