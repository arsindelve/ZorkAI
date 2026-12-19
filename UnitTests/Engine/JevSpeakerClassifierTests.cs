using GameEngine;
using GameEngine.Web;
using Model.Interface;
using ZorkAI.Jev;

namespace UnitTests.Engine;

/// <summary>
///     The classifier only builds the question and reads the answers; the request, key and retries belong to
///     the shared Jev client (see <c>UnitTests/Jev/JevClientTests.cs</c>), so <see cref="IJevClient" /> is
///     stubbed here.
/// </summary>
[TestFixture]
public class JevSpeakerClassifierTests
{
    private static readonly Dictionary<string, string> Candidates = new() { ["blather"] = "Ensign Blather" };

    private Mock<IJevClient> _jev = null!;

    [SetUp]
    public void SetUp()
    {
        Repository.Reset();
        _jev = new Mock<IJevClient>();
    }

    [TearDown]
    public void TearDown() => Repository.Reset();

    private static JevAnswer Choice(string choice, double confidence) =>
        new("choice", null, choice, confidence, null, "{}");

    private void JevAnswers(IReadOnlyDictionary<string, JevAnswer>? answers) =>
        _jev.Setup(j => j.AskAsync(It.IsAny<string>(), It.IsAny<object>(),
                It.IsAny<IReadOnlyDictionary<string, JevQuestion>>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(answers);

    private static readonly Dictionary<string, JevAnswer> TwoAnswers = new()
    {
        ["q0"] = Choice("blather", 0.97),
        ["q1"] = Choice("none", 0.88)
    };

    [Test]
    public async Task Should_AskOneQuestionPerQuote_InOneCall()
    {
        JevAnswers(TwoAnswers);

        await new JevSpeakerClassifier(_jev.Object).Classify(
            "Blather barks, \"Move it!\" A sign reads \"Deck Nine.\"", ["Move it!", "Deck Nine."], Candidates);

        var call = _jev.Invocations.Single();
        call.Arguments[0].Should().Be(JevSpeakerClassifier.Feature);
        ((string)call.Arguments[1]).Should().StartWith("Blather barks");
        call.Arguments[3].Should().Be("jev-1.13.0", "the classifier pins its own model, whatever the shared default");

        var questions = (IReadOnlyDictionary<string, JevQuestion>)call.Arguments[2];
        questions.Keys.Should().Equal("q0", "q1");
        var first = questions["q0"];
        first.Type.Should().Be("choice");
        first.Instructions.Should().Contain("\"Move it!\"");
        ((IReadOnlyDictionary<string, string>)first.Criteria).Keys
            .Should().BeEquivalentTo("blather", SpeakerVerdict.None);
    }

    [Test]
    public async Task Should_ReturnTheChoiceAndConfidence_ForEachQuote_InOrder()
    {
        JevAnswers(TwoAnswers);

        var verdicts = await new JevSpeakerClassifier(_jev.Object)
            .Classify("passage", ["Move it!", "Deck Nine."], Candidates);

        verdicts.Should().Equal(new SpeakerVerdict("blather", 0.97), new SpeakerVerdict("none", 0.88));
    }

    [Test]
    public async Task Should_ReturnNull_When_JevReturnsNull()
    {
        JevAnswers(null);

        var verdicts = await new JevSpeakerClassifier(_jev.Object).Classify("passage", ["Move it!"], Candidates);

        verdicts.Should().BeNull();
    }

    [Test]
    public async Task Should_ReturnNull_When_AnAnswerIsMissing()
    {
        JevAnswers(new Dictionary<string, JevAnswer> { ["q0"] = Choice("blather", 0.97) });

        var verdicts = await new JevSpeakerClassifier(_jev.Object)
            .Classify("passage", ["Move it!", "Deck Nine."], Candidates);

        verdicts.Should().BeNull();
    }

    [Test]
    public async Task Should_NotCallJev_When_ThereAreNoQuotes()
    {
        var verdicts = await new JevSpeakerClassifier(_jev.Object).Classify("passage", [], Candidates);

        verdicts.Should().BeEmpty();
        _jev.Invocations.Should().BeEmpty();
    }
}
