using System.Text.RegularExpressions;
using GameEngine;
using GameEngine.Web;
using Model.Interface;

namespace UnitTests.Engine;

[TestFixture]
public class CharacterVoicesTests
{
    private const string BlatherVoice = "blather-voice";
    private const string AmbassadorVoice = "ambassador-voice";

    private static readonly CharacterVoice Blather =
        new("blather", BlatherVoice, "Blather", new Regex(@"\bBlather\b"));

    private static readonly CharacterVoice Ambassador =
        new("ambassador", AmbassadorVoice, "The ambassador", new Regex(@"\bambassador\b", RegexOptions.IgnoreCase));

    private Mock<ISpeakerClassifier> _classifier = null!;

    [SetUp]
    public void SetUp()
    {
        Repository.Reset();
        _classifier = new Mock<ISpeakerClassifier>();
    }

    [TearDown]
    public void TearDown() => Repository.Reset();

    private CharacterVoices Voices() => new([Blather, Ambassador], _classifier.Object);

    private void Answers(params (string Speaker, double Confidence)[] verdicts) =>
        _classifier.Setup(c => c.Classify(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(verdicts.Select(v => new SpeakerVerdict(v.Speaker, v.Confidence)).ToList());

    [Test]
    public async Task Should_GiveTheCharacterTheirQuotedWords_AndTheNarratorTheRest()
    {
        Answers(("blather", 0.97));

        var segments = await Voices().Split(
            "Blather scowls. \"Thirty more demerits for wasting my time!\" He stalks off.");

        segments.Should().Equal(
            new VoicedSegment("Blather scowls.", null),
            new VoicedSegment("Thirty more demerits for wasting my time!", BlatherVoice),
            new VoicedSegment("He stalks off.", null));
    }

    [Test]
    public async Task Should_JoinAPairOfQuotes_SplitByAnAttribution()
    {
        Answers(("blather", 0.95), ("blather", 0.93));

        var segments = await Voices().Split(
            "Blather studies your work. \"You call this polishing, Ensign Seventh Class?\" he sneers. " +
            "\"We have a position for you.\"");

        segments.Should().Equal(
            new VoicedSegment("Blather studies your work.", null),
            new VoicedSegment("You call this polishing, Ensign Seventh Class?", BlatherVoice),
            new VoicedSegment("he sneers.", null),
            new VoicedSegment("We have a position for you.", BlatherVoice));
    }

    [Test]
    public async Task Should_LeaveALineToTheNarrator_When_TheClassifierIsNotClearlySure()
    {
        // The owner's rule: not CLEARLY one of the voiced characters means the narrator, always.
        Answers(("ambassador", CharacterVoices.MinimumConfidence - 0.01));

        var segments = await Voices().Split("The ambassador wheezes. \"Greetings, deck-scrubber.\"");

        segments.Should().Equal(new VoicedSegment("The ambassador wheezes. \"Greetings, deck-scrubber.\"", null));
    }

    [Test]
    public async Task Should_LeaveALineToTheNarrator_When_NoneOfTheCharactersSpeaksIt()
    {
        Answers(("none", 0.99));

        var segments = await Voices().Split("Blather points at a sign reading \"Deck Nine.\"");

        segments.Should().ContainSingle().Which.VoiceId.Should().BeNull();
    }

    [Test]
    public async Task Should_NotAskTheClassifier_When_NoVoicedCharacterIsNamed()
    {
        // Veldina, recordings and signs: no one with a voice is in the turn, so there is nothing to decide.
        var text = "Veldina bows. \"I am Veldina, leader of Resida.\"";

        var segments = await Voices().Split(text);

        segments.Should().Equal(new VoicedSegment(text, null));
        _classifier.VerifyNoOtherCalls();
    }

    [Test]
    public async Task Should_NotAskTheClassifier_When_ThereAreNoQuotes()
    {
        var segments = await Voices().Split("Blather swaggers in.");

        segments.Should().Equal(new VoicedSegment("Blather swaggers in.", null));
        _classifier.VerifyNoOtherCalls();
    }

    [Test]
    public async Task Should_OfferOnlyTheCharactersTheTurnNames()
    {
        Answers(("blather", 0.99));

        await Voices().Split("Blather barks, \"Move it!\"");

        _classifier.Verify(c => c.Classify(It.IsAny<string>(), new[] { "Move it!" },
            It.Is<IReadOnlyDictionary<string, string>>(d => d.Keys.SequenceEqual(new[] { "blather" })),
            It.IsAny<CancellationToken>()));
    }

    [Test]
    public async Task Should_IgnoreAnAnswerNamingACharacterThatWasNotOffered()
    {
        Answers(("floyd", 0.99));

        var segments = await Voices().Split("Blather barks, \"Move it!\"");

        segments.Should().ContainSingle().Which.VoiceId.Should().BeNull();
    }

    [Test]
    public async Task Should_LeaveTheTurnToTheNarrator_When_TheClassifierIsUnavailable()
    {
        _classifier.Setup(c => c.Classify(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<SpeakerVerdict>?)null);

        var segments = await Voices().Split("Blather barks, \"Move it!\"");

        segments.Should().Equal(new VoicedSegment("Blather barks, \"Move it!\"", null));
    }

    [Test]
    public async Task Should_LeaveTheTurnToTheNarrator_When_TheClassifierThrows()
    {
        _classifier.Setup(c => c.Classify(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("down"));

        var segments = await Voices().Split("Blather barks, \"Move it!\"");

        segments.Should().ContainSingle().Which.VoiceId.Should().BeNull();
    }

    [Test]
    public async Task Should_LeaveTheTurnToTheNarrator_When_TheClassifierAnswersTheWrongNumberOfQuotes()
    {
        Answers(("blather", 0.99));

        var segments = await Voices().Split("Blather barks, \"Move it!\" and \"Faster!\"");

        segments.Should().ContainSingle().Which.VoiceId.Should().BeNull();
    }

    [Test]
    public async Task Should_GiveUpOnTheClassifier_AfterTheTimeout()
    {
        _classifier.Setup(c => c.Classify(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .Returns<string, IReadOnlyList<string>, IReadOnlyDictionary<string, string>, CancellationToken>(
                async (_, _, _, token) =>
                {
                    await Task.Delay(Timeout.Infinite, token);
                    return null;
                });

        var voices = new CharacterVoices([Blather], _classifier.Object, classifierTimeout: TimeSpan.FromMilliseconds(20));

        var segments = await voices.Split("Blather barks, \"Move it!\"");

        segments.Should().ContainSingle().Which.VoiceId.Should().BeNull();
    }

    [Test]
    public async Task Should_VoiceCurlyQuotes_TheWayTheModelsSometimesWriteThem()
    {
        Answers(("ambassador", 0.96));

        var segments = await Voices().Split("The ambassador says, “All humans look alike to me.”");

        segments.Should().Equal(
            new VoicedSegment("The ambassador says,", null),
            new VoicedSegment("All humans look alike to me.", AmbassadorVoice));
    }
}
