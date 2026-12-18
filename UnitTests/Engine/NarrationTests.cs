using System.Text.RegularExpressions;
using GameEngine;
using GameEngine.Web;
using Model.Interface;
using Model.Web;

namespace UnitTests.Engine;

[TestFixture]
public class NarrationTests
{
    private const string Token = "issued-token";

    private Mock<ITextToSpeechClient> _tts = null!;

    [SetUp]
    public void SetUp()
    {
        Repository.Reset();
        _tts = new Mock<ITextToSpeechClient>();
        _tts.Setup(t => t.IsNarrationTokenValid(It.IsAny<string>(), It.IsAny<string?>(), Token)).ReturnsAsync(true);
        _tts.Setup(t => t.Synthesize(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NarrationAudio([1, 2, 3], "audio/mpeg"));
    }

    [TearDown]
    public void TearDown() => Repository.Reset();

    [TestFixture]
    public class SpeakMethod : NarrationTests
    {
        [Test]
        public async Task Should_EncodeTheAudioAsBase64()
        {
            var result = await Narration.Speak(_tts.Object, new NarrationRequest("Hello.", null, Token));

            result.Authorized.Should().BeTrue();
            result.Audio.Should().Be(new NarrationResponse(Convert.ToBase64String([1, 2, 3]), "audio/mpeg"));
        }

        [Test]
        public async Task Should_ReturnNoAudio_When_ThereIsNoAudio()
        {
            _tts.Setup(t => t.Synthesize(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((NarrationAudio?)null);

            var result = await Narration.Speak(_tts.Object, new NarrationRequest("Hello.", null, Token));

            result.Authorized.Should().BeTrue();
            result.Audio.Should().BeNull();
        }

        [Test]
        public async Task Should_RefuseText_TheServerDidNotIssue()
        {
            // The endpoint used to speak any text from anyone, billing the account and lending the
            // narrator's voice to whatever a caller wanted said.
            var result = await Narration.Speak(_tts.Object,
                new NarrationRequest("Say something rude.", null, "forged-token"));

            result.Authorized.Should().BeFalse();
            result.Audio.Should().BeNull();
            _tts.Verify(t => t.Synthesize(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Test]
        public async Task Should_SpeakTheResponseWithoutItsRoomName()
        {
            await Narration.Speak(_tts.Object,
                new NarrationRequest("North of House\nYou are facing the north side.", "North of House", Token));

            _tts.Verify(t => t.Synthesize("You are facing the north side.", It.IsAny<CancellationToken>()));
        }

        [Test]
        public async Task Should_SpeakOnlyTheOpeningDescription_When_TheGameOpens()
        {
            await Narration.Speak(_tts.Object,
                new NarrationRequest("ZORK AI One\nRevision 76\n\nHall (North)\nA brass lamp is here.",
                    "Hall (North)", Token, Opening: true));

            _tts.Verify(t => t.Synthesize("A brass lamp is here.", It.IsAny<CancellationToken>()));
        }

        [Test]
        public async Task Should_KeepAngleBracketedGameText()
        {
            // The client used to strip anything in <...> as if it were HTML, so Planetfall's comm
            // message lost its "<reepeet mesij>". The server now speaks the raw game text.
            await Narration.Speak(_tts.Object,
                new NarrationRequest("Tiim iz kritikul. <reepeet\nmesij>", null, Token));

            _tts.Verify(t => t.Synthesize("Tiim iz kritikul. <reepeet\nmesij>", It.IsAny<CancellationToken>()));
        }
    }

    [TestFixture]
    public class SpeakInCharacter : NarrationTests
    {
        private const string BlatherVoice = "blather-voice";
        private const string Turn = "Blather scowls. \"Thirty more demerits!\" He stalks off.";

        private Mock<ISpeakerClassifier> _classifier = null!;
        private CharacterVoices _voices = null!;

        [SetUp]
        public void SetUpVoices()
        {
            _classifier = new Mock<ISpeakerClassifier>();
            _voices = new CharacterVoices(
                [new CharacterVoice("blather", BlatherVoice, "Blather", new Regex(@"\bBlather\b"))],
                _classifier.Object);

            _tts.Setup(t => t.Synthesize("Blather scowls.", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new NarrationAudio([1], "audio/mpeg"));
            _tts.Setup(t => t.SynthesizeInVoice("Thirty more demerits!", BlatherVoice, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new NarrationAudio([2, 2], "audio/mpeg"));
            _tts.Setup(t => t.Synthesize("He stalks off.", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new NarrationAudio([3], "audio/mpeg"));
        }

        private void Classifies(double confidence) =>
            _classifier.Setup(c => c.Classify(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(),
                    It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([new SpeakerVerdict("blather", confidence)]);

        [Test]
        public async Task Should_JoinTheNarratorAndCharacterClips_InTheOrderTheyAreSpoken()
        {
            Classifies(0.98);

            var result = await Narration.Speak(_tts.Object, new NarrationRequest(Turn, null, Token),
                characterVoices: _voices);

            result.Audio.Should().Be(new NarrationResponse(Convert.ToBase64String([1, 2, 2, 3]), "audio/mpeg"));
        }

        [Test]
        public async Task Should_HaveTheNarratorReadItAll_When_NoLineIsClearlyACharacters()
        {
            Classifies(0.5);

            await Narration.Speak(_tts.Object, new NarrationRequest(Turn, null, Token), characterVoices: _voices);

            _tts.Verify(t => t.Synthesize(Turn, It.IsAny<CancellationToken>()));
            _tts.Verify(t => t.SynthesizeInVoice(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Test]
        public async Task Should_HaveTheNarratorReadItAll_When_ACharacterClipFails()
        {
            // Half a turn missing would be worse than the narrator reading it whole.
            Classifies(0.98);
            _tts.Setup(t => t.SynthesizeInVoice(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((NarrationAudio?)null);

            var result = await Narration.Speak(_tts.Object, new NarrationRequest(Turn, null, Token),
                characterVoices: _voices);

            result.Audio.Should().Be(new NarrationResponse(Convert.ToBase64String([1, 2, 3]), "audio/mpeg"));
            _tts.Verify(t => t.Synthesize(Turn, It.IsAny<CancellationToken>()));
        }

        [Test]
        public async Task Should_NotAskWhoIsSpeaking_When_TheTokenIsForged()
        {
            await Narration.Speak(_tts.Object, new NarrationRequest(Turn, null, "forged"), characterVoices: _voices);

            _classifier.VerifyNoOtherCalls();
        }
    }

    [TestFixture]
    public class SignMethod : NarrationTests
    {
        private static GameResponse Response(string text, string location) =>
            new(text, location, 1, 0, 0, null, null, [], [], new(), new());

        [Test]
        public async Task Should_AttachATokenForTheResponseAndRoom()
        {
            _tts.Setup(t => t.CreateNarrationToken("You go north.", "Kitchen")).ReturnsAsync("tok");

            var signed = await Narration.Sign(_tts.Object, Response("You go north.", "Kitchen"));

            signed.NarrationToken.Should().Be("tok");
            signed.Response.Should().Be("You go north.");
        }

        [Test]
        public async Task Should_LeaveTheResponseUnsigned_When_ThereIsNoNarrator()
        {
            var signed = await Narration.Sign(null, Response("You go north.", "Kitchen"));

            signed.NarrationToken.Should().BeNull();
        }

        [Test]
        public async Task Should_LeaveTheResponseUnsigned_When_SigningFails()
        {
            _tts.Setup(t => t.CreateNarrationToken(It.IsAny<string>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var signed = await Narration.Sign(_tts.Object, Response("You go north.", "Kitchen"));

            signed.NarrationToken.Should().BeNull("narration must never break a game turn");
        }
    }

    [TestFixture]
    public class WithoutRoomNameMethod : NarrationTests
    {
        [Test]
        public void Should_DropTheRoomNameLine()
        {
            NarrationScript.WithoutRoomName("North of House\r\nYou are facing the north side.\r\n", "North of House")
                .Should().Be("You are facing the north side.\r\n");
        }

        [Test]
        public void Should_MatchTheRoomNameRegardlessOfCapitalisation()
        {
            NarrationScript.WithoutRoomName("West of House\nYou are standing in a field.", "West Of House")
                .Should().Be("You are standing in a field.");
        }

        [Test]
        public void Should_LeaveAResponseWithoutARoomLineAlone()
        {
            NarrationScript.WithoutRoomName("Taken.", "West Of House").Should().Be("Taken.");
        }

        [Test]
        public void Should_NotCutTheRoomNameOutOfASentence()
        {
            const string text = "You can see the Kitchen from here.";
            NarrationScript.WithoutRoomName(text, "Kitchen").Should().Be(text);
        }

        [Test]
        public void Should_TreatRegexCharactersInTheNameLiterally()
        {
            NarrationScript.WithoutRoomName("Hall (North)\nA lamp is here.", "Hall (North)")
                .Should().Be("A lamp is here.");
        }

        [Test]
        public void Should_ChangeNothing_When_ThereIsNoRoomName()
        {
            NarrationScript.WithoutRoomName("Taken.", null).Should().Be("Taken.");
        }
    }

    [TestFixture]
    public class OpeningDescriptionMethod : NarrationTests
    {
        [Test]
        public void Should_StartANewGameAtTheRoomDescription()
        {
            var newGame = string.Join("\r\n", "", "ZORK AI One: The Great Underground Empire Re-Imagined",
                "ZORK is a registered trademark of Infocom, Inc.", "Revision 76 / Serial number 840509", "",
                "West of House",
                "You are standing in an open field west of a white house, with a boarded front door.",
                "There is a small mailbox here.", "");

            NarrationScript.OpeningDescription(newGame, "West Of House").Should().Be(
                "You are standing in an open field west of a white house, with a boarded front door.\n" +
                "There is a small mailbox here.");
        }

        [Test]
        public void Should_SpeakOnlyTheCurrentRoom_ForAReturningPlayersTranscript()
        {
            var history = string.Join("\n", "> go west", "West of House", "You are standing in an open field.", "",
                "> go north", "North of House", "You are facing the north side of a white house.", "",
                "> inventory", "You are empty-handed.");

            NarrationScript.OpeningDescription(history, "North of House")
                .Should().Be("You are facing the north side of a white house.");
        }

        [Test]
        public void Should_OpenPlanetfallWithItsPrologue_ThenTheFirstRoom()
        {
            var planetfall = string.Join("\n", "Infocom interactive fiction - a science fiction story",
                "PLANETFALL is a registered trademark of Infocom, Inc.", "",
                "Another routine day of drudgery aboard the Stellar Patrol Ship Feinstein.", "", "Deck Nine",
                "This is a featureless corridor.");

            NarrationScript.OpeningDescription(planetfall, "Deck Nine").Should().Be(
                "Another routine day of drudgery aboard the Stellar Patrol Ship Feinstein.\n\n" +
                "This is a featureless corridor.");
        }

        [Test]
        public void Should_SpeakAFreshLook_WithoutTheRoomName()
        {
            NarrationScript.OpeningDescription("West of House\nYou are standing in an open field.", "West Of House")
                .Should().Be("You are standing in an open field.");
        }

        [Test]
        public void Should_SayNothing_When_ThereIsNothingPastTheTitleBlock()
        {
            NarrationScript.OpeningDescription("Welcome back.", "Kitchen").Should().BeEmpty();
            NarrationScript.OpeningDescription("> look\nIt is dark.", "Kitchen").Should().BeEmpty();
        }
    }
}
