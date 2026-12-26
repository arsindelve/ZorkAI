using ChatLambda;
using FluentAssertions;
using OpenAI.Chat;
using ZorkAI.OpenAI;

namespace UnitTests.SelfHosted;

/// <summary>
///     Tests for the deterministic half of the local conversation classifier (issue #383): pulling
///     a classification out of whatever a local model produced. The model call itself is
///     nondeterministic and not unit-tested; on failure the classifier returns (false, "") and the
///     engine's direct-address fast paths take over.
/// </summary>
public class LocalParseConversationTests
{
    [TestCase("talk to floyd", "talk", "Hello!")]
    [TestCase("talk to the robot", "talk to the robot", "Hello!")]
    [TestCase("talk to blather", "talk to me", "Hello!")]
    [TestCase("talk to the alien ambassador", "talk to the alien ambassador", "Hello!")]
    [TestCase("speak with the ambassador", "speak with the ambassador", "Hello!")]
    [TestCase("greet floyd", "greet", "Hello!")]
    [TestCase("greet blather", "greet him", "Hello!")]
    [TestCase("insult Blather", "insult him", "You idiot!")]
    [TestCase("what is blather doing", "what is blather doing?", "What are you doing?")]
    public async Task Should_ResolveCharacterInput_BeforeAnEchoingModel(string input, string echo, string expected)
    {
        var client = EchoingModel(echo);

        var result = await new LocalParseConversation(client.Object).ParseAsync(input);

        result.Should().Be((true, expected));
        client.VerifyNoOtherCalls();
    }

    [TestCase("kick Floyd", "kick")]
    [TestCase("push floyd", "push")]
    [TestCase("turn on floyd", "turn on")]
    [TestCase("follow floyd", "follow me")]
    [TestCase("give the key to floyd", "give the key")]
    [TestCase("show the card to floyd", "show the card")]
    public async Task Should_ResolveCharacterInput_AsPlayerAction_When_ModelMisreadsIt(string input, string echo)
    {
        var client = EchoingModel(echo);

        var result = await new LocalParseConversation(client.Object).ParseAsync(input);

        result.Should().Be((false, string.Empty));
    }

    [TestCase("tell floyd to follow me", "follow me")]
    [TestCase("talk to floyd about the lab", "what about the lab?")]
    [TestCase("floyd, give the key to blather", "give the key to blather")]
    [TestCase("ask ambassador about his home planet", "what's your home planet?")]
    public async Task Should_PreserveExplicitDialogue_When_TheModelRewritesIt(string input, string speech)
    {
        var client = EchoingModel(speech);
        var result = await new LocalParseConversation(client.Object).ParseAsync(input);
        result.Should().Be((true, speech));
    }

    private static Mock<IChatCompletionClient> EchoingModel(string rewrite)
    {
        var client = new Mock<IChatCompletionClient>();
        client.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(), It.IsAny<ChatCompletionOptions>()))
            .ReturnsAsync(System.Text.Json.JsonSerializer.Serialize(new { is_conversational = true, rewritten = rewrite }));
        return client;
    }

    [Test]
    public void Should_ParseCleanClassification()
    {
        var parsed = LocalParseConversation.TryExtractClassification(
            "{\"is_conversational\": true, \"rewritten\": \"go north\"}",
            out var isConversational, out var rewritten);

        parsed.Should().BeTrue();
        isConversational.Should().BeTrue();
        rewritten.Should().Be("go north");
    }

    [Test]
    public void Should_ParseNonConversationalClassification()
    {
        var parsed = LocalParseConversation.TryExtractClassification(
            "{\"is_conversational\": false, \"rewritten\": \"\"}",
            out var isConversational, out var rewritten);

        parsed.Should().BeTrue();
        isConversational.Should().BeFalse();
        rewritten.Should().BeEmpty();
    }

    [Test]
    public void Should_TolerateCodeFencesAndProse()
    {
        var raw = "Here is my analysis:\n```json\n{\"is_conversational\": true, \"rewritten\": \"wait here\"}\n```";

        var parsed = LocalParseConversation.TryExtractClassification(raw, out var isConversational, out var rewritten);

        parsed.Should().BeTrue();
        isConversational.Should().BeTrue();
        rewritten.Should().Be("wait here");
    }

    [Test]
    public void Should_AcceptAlternatePropertyNames()
    {
        var parsed = LocalParseConversation.TryExtractClassification(
            "{\"isConversational\": true, \"response\": \"what happened?\"}",
            out var isConversational, out var rewritten);

        parsed.Should().BeTrue();
        isConversational.Should().BeTrue();
        rewritten.Should().Be("what happened?");
    }

    [Test]
    public void Should_Fail_When_ClassificationBoolIsMissing()
    {
        var parsed = LocalParseConversation.TryExtractClassification(
            "{\"rewritten\": \"go north\"}", out _, out _);

        parsed.Should().BeFalse();
    }

    [TestCase("total garbage")]
    [TestCase("{broken json")]
    [TestCase("")]
    [TestCase(null)]
    public void Should_Fail_When_OutputIsUnusable(string? raw)
    {
        LocalParseConversation.TryExtractClassification(raw, out var isConversational, out _).Should().BeFalse();
        isConversational.Should().BeFalse();
    }
}
