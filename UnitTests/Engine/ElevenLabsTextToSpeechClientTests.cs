using System.Net;
using GameEngine.Web;

namespace UnitTests.Engine;

[TestFixture]
public class ElevenLabsTextToSpeechClientTests
{
    private const string VoiceId = "voice-123";

    /// <summary>Records every request and answers with a canned response; no network.</summary>
    private sealed class StubHandler(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request, body));
            var response = new HttpResponseMessage(status) { Content = new ByteArrayContent([9, 8, 7]) };
            response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/mpeg");
            return response;
        }
    }

    private static ElevenLabsTextToSpeechClient Client(StubHandler handler, string? key = "secret-key") =>
        new(new HttpClient(handler), () => Task.FromResult(key), VoiceId);

    [Test]
    public async Task Should_PostTextToTheConfiguredVoice_WithTheApiKey()
    {
        var handler = new StubHandler();

        var audio = await Client(handler).Synthesize("You are in a room.");

        audio.Should().NotBeNull();
        audio!.Audio.Should().Equal(9, 8, 7);
        audio.ContentType.Should().Be("audio/mpeg");
        var (request, body) = handler.Requests.Single();
        request.RequestUri!.AbsolutePath.Should().Be($"/v1/text-to-speech/{VoiceId}");
        request.Headers.GetValues("xi-api-key").Should().Equal("secret-key");
        body.Should().Contain("\"text\":\"You are in a room.\"");
        body.Should().Contain(ElevenLabsTextToSpeechClient.ModelId);
    }

    [Test]
    public async Task Should_ReturnNull_AndNotCallTheApi_When_NoKey()
    {
        var handler = new StubHandler();

        var audio = await Client(handler, key: null).Synthesize("Hello.");

        audio.Should().BeNull();
        handler.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task Should_ReturnNull_When_KeyProviderThrows()
    {
        var handler = new StubHandler();
        var client = new ElevenLabsTextToSpeechClient(new HttpClient(handler),
            () => throw new InvalidOperationException("no secret"), VoiceId);

        (await client.Synthesize("Hello.")).Should().BeNull();
        handler.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task Should_ReturnNull_When_TheApiRefuses()
    {
        var handler = new StubHandler(HttpStatusCode.Unauthorized);

        (await Client(handler).Synthesize("Hello.")).Should().BeNull();
    }

    [Test]
    public async Task Should_ReturnNull_AndNotCallTheApi_When_TextIsBlank()
    {
        var handler = new StubHandler();

        (await Client(handler).Synthesize("  \n\t ")).Should().BeNull();
        handler.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task Should_ServeRepeatedTextFromCache_SoItIsOnlyBilledOnce()
    {
        var handler = new StubHandler();
        var client = Client(handler);

        await client.Synthesize("Taken.");
        var second = await client.Synthesize("Taken.");

        second.Should().NotBeNull();
        handler.Requests.Should().HaveCount(1);
    }

    [Test]
    public async Task Should_NotCacheFailures()
    {
        var handler = new StubHandler(HttpStatusCode.InternalServerError);
        var client = Client(handler);

        await client.Synthesize("Taken.");
        await client.Synthesize("Taken.");

        handler.Requests.Should().HaveCount(2);
    }

    [Test]
    public void PrepareText_Should_CollapseWhitespace()
    {
        ElevenLabsTextToSpeechClient.PrepareText("West of House\n\n    You are standing  in an open field.")
            .Should().Be("West of House You are standing in an open field.");
    }

    [Test]
    public void PrepareText_Should_CutLongTextAtASentenceBoundary()
    {
        var sentence = "The troll swings his axe. ";
        var text = string.Concat(Enumerable.Repeat(sentence, 100));

        var prepared = ElevenLabsTextToSpeechClient.PrepareText(text);

        prepared.Length.Should().BeLessThanOrEqualTo(ElevenLabsTextToSpeechClient.MaxCharacters);
        prepared.Should().EndWith("axe.");
    }
}
