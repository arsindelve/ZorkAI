using GameEngine.Web;
using Model.Interface;
using Model.Web;

namespace UnitTests.Engine;

[TestFixture]
public class NarrationTests
{
    [Test]
    public async Task Speak_Should_EncodeTheAudioAsBase64()
    {
        var tts = new Mock<ITextToSpeechClient>();
        tts.Setup(t => t.Synthesize("Hello.", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NarrationAudio([1, 2, 3], "audio/mpeg"));

        var response = await Narration.Speak(tts.Object, new NarrationRequest("Hello."));

        response.Should().Be(new NarrationResponse(Convert.ToBase64String([1, 2, 3]), "audio/mpeg"));
    }

    [Test]
    public async Task Speak_Should_ReturnNull_When_ThereIsNoAudio()
    {
        var tts = new Mock<ITextToSpeechClient>();
        tts.Setup(t => t.Synthesize(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((NarrationAudio?)null);

        (await Narration.Speak(tts.Object, new NarrationRequest("Hello."))).Should().BeNull();
    }
}
