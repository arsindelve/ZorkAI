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

        await Voices().Split("Blather glares at you. \"Move it!\"");

        _classifier.Verify(c => c.Classify(It.IsAny<string>(), new[] { "Move it!" },
            It.Is<IReadOnlyDictionary<string, string>>(d => d.Keys.SequenceEqual(new[] { "blather" })),
            It.IsAny<CancellationToken>()));
    }

    [Test]
    public async Task Should_IgnoreAnAnswerNamingACharacterThatWasNotOffered()
    {
        Answers(("floyd", 0.99));

        var segments = await Voices().Split("Blather glares at you. \"Move it!\"");

        segments.Should().ContainSingle().Which.VoiceId.Should().BeNull();
    }

    [Test]
    public async Task Should_LeaveTheTurnToTheNarrator_When_TheClassifierIsUnavailable()
    {
        _classifier.Setup(c => c.Classify(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<SpeakerVerdict>?)null);

        var segments = await Voices().Split("Blather glares at you. \"Move it!\"");

        segments.Should().Equal(new VoicedSegment("Blather glares at you. \"Move it!\"", null));
    }

    [Test]
    public async Task Should_LeaveTheTurnToTheNarrator_When_TheClassifierThrows()
    {
        _classifier.Setup(c => c.Classify(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("down"));

        var segments = await Voices().Split("Blather glares at you. \"Move it!\"");

        segments.Should().ContainSingle().Which.VoiceId.Should().BeNull();
    }

    [Test]
    public async Task Should_LeaveTheTurnToTheNarrator_When_TheClassifierAnswersTheWrongNumberOfQuotes()
    {
        Answers(("blather", 0.99));

        var segments = await Voices().Split("Blather glares at you. \"Move it!\" Then: \"Faster!\"");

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

        var segments = await voices.Split("Blather glares at you. \"Move it!\"");

        segments.Should().ContainSingle().Which.VoiceId.Should().BeNull();
    }

    [Test]
    public async Task Should_VoiceALineTheTextAttributesByName_EvenWhenTheClassifierIsUnsure()
    {
        // From a live game: Jev scored the first line 0.04-0.3 (the quote-within-a-quote reads like the
        // player talking), so the narrator read it and Blather read the other two. "Blather snaps," right
        // before the quote is as clear as attribution gets.
        Answers(("blather", 0.3), ("blather", 1.0));

        var segments = await Voices().Split(
            "Blather snaps, \"'Kiss my ass,' says Ensign Seventh Class! Astounding rot!\" He paces. " +
            "Blather declares, \"For that phrase alone, six demerits!\" " +
            "\"I said to return to your post, Ensign Seventh Class!\" bellows Blather.");

        // The last two quotes are adjacent, so they join into one clip in Blather's voice.
        segments.Where(s => s.VoiceId == BlatherVoice).Select(s => s.Text).Should().Equal(
            "'Kiss my ass,' says Ensign Seventh Class! Astounding rot!",
            "For that phrase alone, six demerits! I said to return to your post, Ensign Seventh Class!");
    }

    [Test]
    public async Task Should_NotAskTheClassifier_When_EveryQuoteIsAttributedByName()
    {
        var segments = await Voices().Split("The ambassador remarks, \"All humans look alike to me.\"");

        segments.Should().Equal(
            new VoicedSegment("The ambassador remarks,", null),
            new VoicedSegment("All humans look alike to me.", AmbassadorVoice));
        _classifier.VerifyNoOtherCalls();
    }

    [TestCase("Blather points at a sign reading \"Deck Nine.\"")]
    [TestCase("The ambassador hands you a brochure titled \"Our Proud Exports.\"")]
    [TestCase("Blather swaggers in. \"Twenty demerits!\"")]
    public async Task Should_NotTreatANearbyName_AsAttribution(string text)
    {
        // Too far from the quote, or a sentence apart: these are for the classifier to decide, and it says none.
        Answers(("none", 0.99));

        var segments = await Voices().Split(text);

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
