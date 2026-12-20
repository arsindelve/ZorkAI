using ChatLambda;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ZorkAI.Jev;

namespace UnitTests.LambdaChat;

[TestFixture]
public class SpeechGatedParseConversationTests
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

    private SpeechGatedParseConversation Gate() => new(_inner.Object, _jev.Object);

    [Test]
    public async Task Should_SkipTheClassifier_When_JevIsSureItIsNotSpeech()
    {
        JevSays(0.05);

        var result = await Gate().ParseAsync("examine floyd");

        result.Should().Be((false, string.Empty));
        _inner.Verify(i => i.ParseAsync(It.IsAny<string>()), Times.Never);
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

        _jev.Verify(j => j.AskAsync(SpeechGatedParseConversation.Feature, It.IsAny<object>(),
            It.Is<IReadOnlyDictionary<string, JevQuestion>>(q => q.Count == 1 && q["is_speech"].Type == "noul"),
            SpeechGatedParseConversation.Model, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Should_PassTheLoggerThroughToTheClassifier()
    {
        var logger = new Mock<ILogger>().Object;

        Gate().Logger = logger;

        _inner.Object.Logger.Should().BeSameAs(logger, "GameEngine sets the logger on whatever classifier it is given");
    }
}
