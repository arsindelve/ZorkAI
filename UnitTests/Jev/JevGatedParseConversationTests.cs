using System.Text.Json;
using Amazon.Lambda;
using Amazon.Lambda.Model;
using ChatLambda;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ZorkAI.Jev;

namespace UnitTests.Jev;

[TestFixture]
public class JevGatedParseConversationTests
{
    private Mock<IParseConversation> _inner = null!;
    private Mock<IJevClient> _jev = null!;

    [SetUp]
    public void SetUp()
    {
        _inner = new Mock<IParseConversation>();
        _inner.SetupProperty(i => i.Logger, NullLogger.Instance);
        _inner.Setup(i => i.ParseAsync(It.IsAny<string>())).ReturnsAsync((true, "go north"));
        _jev = new Mock<IJevClient>();
    }

    private void JevSays(double? probability) =>
        _jev.Setup(j => j.AskAsync(It.IsAny<string>(), It.IsAny<object>(),
                It.IsAny<IReadOnlyDictionary<string, JevQuestion>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(probability is { } p
                ? new Dictionary<string, JevAnswer> { ["is_speech"] = new("noul", p, null, null, null, "{}") }
                : null);

    private JevGatedParseConversation Gate() => new(_inner.Object, _jev.Object);

    [TestCase("examine floyd")]
    [TestCase("where is floyd")]
    public async Task Should_SkipTheClassifier_When_JevIsSureItIsNotSpeech(string input)
    {
        JevSays(0.05);

        var result = await Gate().ParseAsync(input);

        result.Should().Be((false, string.Empty));
        _inner.Verify(i => i.ParseAsync(It.IsAny<string>()), Times.Never);
    }

    [TestCase("is floyd ok", 0.06, "are you ok?")]
    [TestCase("what does floyd want", 0.05, "what do you want?")]
    [TestCase("how is floyd", 0.09, "how are you?")]
    [TestCase("Why is Floyd sad?", 0.09, "why are you sad?")]
    [TestCase("does floyd know about the lab", 0.03, "do you know about the lab?")]
    public async Task Should_ForwardThirdPersonQuestions_When_JevRejectsSpeech(
        string input, double probability, string rewrite)
    {
        JevSays(probability);
        _inner.Setup(i => i.ParseAsync(input)).ReturnsAsync((true, rewrite));

        var result = await Gate().ParseAsync(input);

        result.Should().Be((true, rewrite));
        _inner.Verify(i => i.ParseAsync(input), Times.Once);
    }

    [TestCase("what is floyd doing", "What are you doing?")]
    [TestCase("talk to floyd", "Hello!")]
    [TestCase("talk to the robot", "Hello!")]
    [TestCase("talk to blather", "Hello!")]
    [TestCase("talk to the alien ambassador", "Hello!")]
    [TestCase("speak with the ambassador", "Hello!")]
    [TestCase("greet floyd", "Hello!")]
    [TestCase("greet blather", "Hello!")]
    [TestCase("insult Blather", "You idiot!")]
    [TestCase("what is blather doing", "What are you doing?")]
    public async Task Should_ResolveCharacterInput_BeforeJevOrEitherClassifier(string input, string expected)
    {
        JevSays(0.01);

        var result = await Gate().ParseAsync(input);

        result.Should().Be((true, expected));
        _jev.VerifyNoOtherCalls();
        _inner.Verify(i => i.ParseAsync(It.IsAny<string>()), Times.Never);
    }

    [TestCase("examine blather")]
    [TestCase("greet the door")]
    [TestCase("talk to floyd about the lab")]
    [TestCase("what is blather doing to the robot")]
    public async Task Should_PreserveLambdaRejection_When_InputIsNotABareSocialAction(string input)
    {
        JevSays(0.99);

        var result = await GateWithLambdaReply("No").ParseAsync(input);

        result.Should().Be((false, string.Empty));
    }

    [Test]
    public async Task Should_ResolveCharacterInput_BeforeTheDirectLambda()
    {
        var lambda = LambdaWithReply("greet him");
        var classifier = new ParseConversation(lambda.Object, NullLogger<ParseConversation>.Instance);

        var result = await classifier.ParseAsync("greet blather");

        result.Should().Be((true, "Hello!"));
        lambda.VerifyNoOtherCalls();
    }

    private JevGatedParseConversation GateWithLambdaReply(string reply) =>
        new(new ParseConversation(LambdaWithReply(reply).Object, NullLogger<ParseConversation>.Instance), _jev.Object);

    private static Mock<IAmazonLambda> LambdaWithReply(string reply)
    {
        var body = JsonSerializer.Serialize(new { results = new { single_message = reply } });
        var lambda = new Mock<IAmazonLambda>();
        lambda.Setup(l => l.InvokeAsync(It.IsAny<InvokeRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InvokeResponse
            {
                StatusCode = 200,
                Payload = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new { statusCode = 200, body }))
            });
        return lambda;
    }

    [TestCase(0.3)]
    [TestCase(0.49)]
    [TestCase(0.95)]
    public async Task Should_LetTheClassifierDecideAndRewrite_When_JevIsNotSureItIsNotSpeech(double probability)
    {
        JevSays(probability);

        var result = await Gate().ParseAsync("floyd, north");

        result.Should().Be((true, "go north"));
        _inner.Verify(i => i.ParseAsync("floyd, north"), Times.Once);
    }

    [Test]
    public async Task Should_KeepTheClassifiersNo_When_JevThoughtItWasSpeech()
    {
        JevSays(0.9);
        _inner.Setup(i => i.ParseAsync("oil floyd")).ReturnsAsync((false, string.Empty));

        var result = await Gate().ParseAsync("oil floyd");

        result.Should().Be((false, string.Empty), "only a confident Jev no is acted on; the classifier has the final say");
    }

    [Test]
    public async Task Should_BehaveExactlyAsBefore_When_JevGivesNoAnswer()
    {
        JevSays(null);

        var result = await Gate().ParseAsync("floyd, north");

        result.Should().Be((true, "go north"));
        _inner.Verify(i => i.ParseAsync("floyd, north"), Times.Once);
    }

    [Test]
    public async Task Should_AskOneYesNoQuestion_OnThePinnedModel()
    {
        JevSays(0.9);

        await Gate().ParseAsync("floyd, north");

        _jev.Verify(j => j.AskAsync(JevGatedParseConversation.Feature, It.IsAny<object>(),
            It.Is<IReadOnlyDictionary<string, JevQuestion>>(q => q.Count == 1 && q["is_speech"].Type == "noul"),
            JevGatedParseConversation.Model, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Should_PassTheLoggerThroughToTheClassifier()
    {
        var logger = new Mock<ILogger>().Object;

        Gate().Logger = logger;

        _inner.Object.Logger.Should().BeSameAs(logger, "GameEngine sets the logger on whatever classifier it is given");
    }
}
