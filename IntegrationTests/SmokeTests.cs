using ChatLambda;
using GameEngine.Item.ItemProcessor;
using GameEngine.Pronouns;
using Microsoft.Extensions.Logging.Abstractions;
using Model.AIGeneration.Requests;
using OpenAI.Chat;
using Planetfall.AI;
using ZorkAI.Jev;
using ZorkAI.OpenAI;

namespace IntegrationTests;

/// <summary>
///     The cheapest proof that the game's models are there: one tiny call to each model id the code pins, and
///     one real call through each kind of OpenAI client the game uses. Seven OpenAI calls and two Jev calls in
///     all. It says nothing about how good the answers are; the eval suites do that. Run it after changing a
///     model, a key or the client code, before paying for anything bigger:
///     <c>dotnet run scripts/eval.cs -- run smoke</c>.
/// </summary>
[TestFixture]
[Explicit("Calls OpenAI and Jev: about seven and two calls")]
public class SmokeTests
{
    public static IEnumerable<string> OpenAIModels() => AiModels.InUse.Values.Distinct().Order();

    public static IEnumerable<string> JevModels() => new[]
    {
        JevClient.DefaultModel, ScopedPronounResolver.Model, TakeDropSelector.Model, JevGatedParseConversation.Model
    }.Distinct().Order();

    [TestCaseSource(nameof(OpenAIModels))]
    public async Task OpenAI_ThePinnedModelAnswers(string model)
    {
        var client = OpenAIEndpointSettings.Resolve(Environment.GetEnvironmentVariable).CreateClient(model);

        var reply = await client.CompleteChatAsync([new UserChatMessage("Reply with the single word OK.")]);

        reply.Value.Content.Should().NotBeEmpty();
        reply.Value.Content[0].Text.Should().NotBeNullOrWhiteSpace($"{model} should answer");
    }

    [Test]
    public async Task OpenAI_TheCommandParserReadsACommand()
    {
        var intent = await new OpenAIParser(null).AskTheAIParser("walk north",
            "West of House. You are standing in an open field west of a white house.", string.Empty);

        intent.Message.Should().Contain("<intent>move</intent>").And.Contain("<direction>north</direction>");
    }

    [Test]
    public async Task OpenAI_TheNarratorNarrates()
    {
        var narrator = new ChatGPTClient(null)
        {
            SystemPrompt = "You are the narrator of a text adventure. Answer in one short sentence."
        };

        var reply = await narrator.GenerateNarration(
            new CommandHasNoEffectOperationRequest("West of House. An open field west of a white house.", "sing"),
            string.Empty);

        Evals.Prose.ShouldBeSound(reply, maxCharacters: 700);
    }

    [Test]
    public async Task OpenAI_TheCompanionSpeaks()
    {
        var reply = await new ChatGPTClient(null).GenerateCompanionSpeech(new CompanionRequest(
            "Say hello to the player in one short sentence.", "You are Floyd, a cheerful robot."));

        Evals.Prose.ShouldBeSound(reply, maxCharacters: 600);
    }

    [Test]
    public async Task OpenAI_TheTakeAndDropListParserListsWhatToTake()
    {
        var names = await new OpenAITakeAndDropListParser(null).GetListOfItemsToTake("take the key",
            "Storage Room. On a shelf you see an ID card and a key.");

        names.Should().ContainSingle().Which.Should().BeEquivalentTo("key");
    }

    [TestCaseSource(nameof(JevModels))]
    public async Task Jev_ThePinnedModelAnswers(string model)
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set.");
        var jev = new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(15) }, () => Task.FromResult<string?>(key));

        var answers = await jev.AskAsync("eval-smoke", new { input = "floyd, tell me a story" },
            new Dictionary<string, JevQuestion>
            {
                ["is_speech"] = JevQuestion.Noul("Is the player's input words said to a character?",
                    "the input is addressed to a character", "the input is a command to the game")
            }, model);

        answers.Should().NotBeNull($"{model} should answer");
        answers!["is_speech"].Noul.Should().BeGreaterThan(0.5);
    }
}

/// <summary>
///     The same proof for the Floyd Lambda in the delve account: that it can be reached with the credentials
///     in use, and answers both of the questions the game asks it. Two invocations.
/// </summary>
[TestFixture]
[Explicit("Invokes the Floyd Lambda twice: needs AWS credentials for the delve account")]
public class LambdaSmokeTests
{
    [Test]
    public async Task Lambda_SaysWhetherInputIsSpeech()
    {
        var parser = new ParseConversation(null, NullLogger<ParseConversation>.Instance);

        var (isSpeech, rewritten) = await parser.ParseAsync("floyd, go north");

        isSpeech.Should().BeTrue();
        rewritten.Should().NotBeNullOrWhiteSpace();
    }

    [Test]
    public async Task Lambda_FloydAnswers()
    {
        var reply = await new ChatWithFloyd(null).AskFloydAsync("floyd, hello!");

        reply.Message.Should().NotBeNullOrWhiteSpace();
    }
}
