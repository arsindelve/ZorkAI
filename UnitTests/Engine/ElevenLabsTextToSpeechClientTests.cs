using System.Net;
using GameEngine;
using GameEngine.Web;

namespace UnitTests.Engine;

[TestFixture]
public class ElevenLabsTextToSpeechClientTests
{
    private const string VoiceId = "voice-123";

    [SetUp]
    public void SetUp() => Repository.Reset();

    [TearDown]
    public void TearDown() => Repository.Reset();

    /// <summary>Records every request and answers with a canned response; no network.</summary>
    private sealed class StubHandler(HttpStatusCode status = HttpStatusCode.OK, int bodySize = 3) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        public Exception? Throw { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request, body));
            if (Throw is not null)
                throw Throw;

            var bytes = bodySize == 3 ? new byte[] { 9, 8, 7 } : new byte[bodySize];
            var response = new HttpResponseMessage(status) { Content = new ByteArrayContent(bytes) };
            response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/mpeg");
            return response;
        }
    }

    private static ElevenLabsTextToSpeechClient Client(StubHandler handler, string? key = "secret-key") =>
        new(new HttpClient(handler), () => Task.FromResult(key), VoiceId);

    [TestFixture]
    public class SynthesizeMethod : ElevenLabsTextToSpeechClientTests
    {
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
        public async Task Should_TrimTheKey_When_ItWasStoredWithATrailingNewline()
        {
            // A secret pasted with a trailing newline made HttpHeaders.Add throw FormatException, which
            // escaped as a 500 on every narrate request instead of narrating.
            var handler = new StubHandler();

            var audio = await Client(handler, key: "secret-key\n").Synthesize("Hello.");

            audio.Should().NotBeNull();
            handler.Requests.Single().Request.Headers.GetValues("xi-api-key").Should().Equal("secret-key");
        }

        [Test]
        public async Task Should_ReturnNull_When_AnUnexpectedExceptionOccurs()
        {
            var handler = new StubHandler { Throw = new InvalidOperationException("boom") };

            (await Client(handler).Synthesize("Hello.")).Should().BeNull();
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
        public async Task Should_PostToTheGivenVoice_When_SpeakingInCharacter()
        {
            var handler = new StubHandler();

            await Client(handler).SynthesizeInVoice("Twenty demerits!", "blather-voice");

            handler.Requests.Single().Request.RequestUri!.AbsolutePath
                .Should().Be("/v1/text-to-speech/blather-voice");
        }

        [Test]
        public async Task Should_NotServeTheNarratorsClip_ForTheSameWordsInACharactersVoice()
        {
            var handler = new StubHandler();
            var client = Client(handler);

            await client.Synthesize("Twenty demerits!");
            await client.SynthesizeInVoice("Twenty demerits!", "blather-voice");

            handler.Requests.Select(r => r.Request.RequestUri!.AbsolutePath).Should().Equal(
                $"/v1/text-to-speech/{VoiceId}", "/v1/text-to-speech/blather-voice");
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
        public async Task Should_StopCaching_When_TheByteBudgetIsSpent()
        {
            // The cache used to be bounded by entry count alone, so 200 long clips could pin ~100 MB.
            var clip = ElevenLabsTextToSpeechClient.MaxCachedBytes / 2 + 1;
            var handler = new StubHandler(bodySize: clip);
            var client = Client(handler);

            await client.Synthesize("First.");
            await client.Synthesize("Second.");
            await client.Synthesize("Second.");
            await client.Synthesize("First.");

            // "First." fit the budget and is served from cache; "Second." did not and is fetched twice.
            handler.Requests.Select(r => r.Body).Should().HaveCount(3);
            handler.Requests.Count(r => r.Body.Contains("Second.")).Should().Be(2);
        }
    }

    [TestFixture]
    public class ApiKeyResolution : ElevenLabsTextToSpeechClientTests
    {
        [Test]
        public async Task Should_RetryTheKeyLookup_OnceTheBackOffHasPassed()
        {
            // A single failed lookup (secret not yet created, a network blip on a cold start) used to
            // silence narration for the whole life of the warm Lambda.
            var handler = new StubHandler();
            var now = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
            var calls = 0;
            var client = new ElevenLabsTextToSpeechClient(new HttpClient(handler), () =>
            {
                calls++;
                return calls == 1 ? throw new HttpRequestException("blip") : Task.FromResult<string?>("secret-key");
            }, VoiceId, clock: () => now);

            (await client.Synthesize("One.")).Should().BeNull();
            (await client.Synthesize("Two.")).Should().BeNull("the back-off has not passed yet");
            calls.Should().Be(1);

            now += ElevenLabsTextToSpeechClient.KeyRetryInterval;

            (await client.Synthesize("Three.")).Should().NotBeNull();
            calls.Should().Be(2);
        }

        [Test]
        public async Task Should_RetryTheKeyLookup_When_TheFirstLookupFoundNoKey()
        {
            var handler = new StubHandler();
            var now = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
            string? key = null;
            var client = new ElevenLabsTextToSpeechClient(new HttpClient(handler), () => Task.FromResult(key),
                VoiceId, clock: () => now);

            (await client.Synthesize("One.")).Should().BeNull();

            key = "secret-key";
            now += ElevenLabsTextToSpeechClient.KeyRetryInterval;

            (await client.Synthesize("Two.")).Should().NotBeNull();
        }

        [Test]
        public async Task Should_LookTheKeyUpOnlyOnce_When_ItWasFound()
        {
            var calls = 0;
            var client = new ElevenLabsTextToSpeechClient(new HttpClient(new StubHandler()), () =>
            {
                calls++;
                return Task.FromResult<string?>("secret-key");
            }, VoiceId);

            await client.Synthesize("One.");
            await client.Synthesize("Two.");

            calls.Should().Be(1);
        }
    }

    [TestFixture]
    public class NarrationTokens : ElevenLabsTextToSpeechClientTests
    {
        [Test]
        public async Task Should_AcceptATokenItIssued_ForTheSameText()
        {
            var client = Client(new StubHandler());

            var token = await client.CreateNarrationToken("You are in a room.", "Kitchen");

            token.Should().NotBeNullOrEmpty();
            (await client.IsNarrationTokenValid("You are in a room.", "Kitchen", token)).Should().BeTrue();
        }

        [Test]
        public async Task Should_RejectTheToken_When_TheTextWasChanged()
        {
            var client = Client(new StubHandler());
            var token = await client.CreateNarrationToken("You are in a room.", "Kitchen");

            (await client.IsNarrationTokenValid("Say something rude.", "Kitchen", token)).Should().BeFalse();
            (await client.IsNarrationTokenValid("You are in a room.", "Attic", token)).Should().BeFalse();
        }

        [Test]
        public async Task Should_RejectAMissingOrForeignToken()
        {
            var client = Client(new StubHandler());
            var foreign = await Client(new StubHandler(), key: "another-key")
                .CreateNarrationToken("You are in a room.", "Kitchen");

            (await client.IsNarrationTokenValid("You are in a room.", "Kitchen", null)).Should().BeFalse();
            (await client.IsNarrationTokenValid("You are in a room.", "Kitchen", "not-base64!")).Should().BeFalse();
            (await client.IsNarrationTokenValid("You are in a room.", "Kitchen", foreign)).Should().BeFalse();
        }

        [Test]
        public async Task Should_IssueNoToken_When_ThereIsNoKey()
        {
            var client = Client(new StubHandler(), key: null);

            (await client.CreateNarrationToken("You are in a room.", "Kitchen")).Should().BeNull();
            (await client.IsNarrationTokenValid("You are in a room.", "Kitchen", "anything")).Should().BeFalse();
        }
    }

    [TestFixture]
    public class PrepareTextMethod : ElevenLabsTextToSpeechClientTests
    {
        [Test]
        public void Should_CollapseWhitespace()
        {
            ElevenLabsTextToSpeechClient.PrepareText("West of House\n\n    You are standing  in an open field.")
                .Should().Be("West of House You are standing in an open field.");
        }

        [Test]
        public void Should_CutLongTextAtASentenceBoundary()
        {
            var text = string.Concat(Enumerable.Repeat("The troll swings his axe. ", 100));

            var prepared = ElevenLabsTextToSpeechClient.PrepareText(text);

            prepared.Length.Should().BeLessThanOrEqualTo(ElevenLabsTextToSpeechClient.MaxCharacters);
            prepared.Should().EndWith("axe.");
        }

        [Test]
        public void Should_CutAtAWordBoundary_When_ThereIsNoSentenceEnd()
        {
            var text = string.Concat(Enumerable.Repeat("troll axes ", 200));

            var prepared = ElevenLabsTextToSpeechClient.PrepareText(text);

            prepared.Length.Should().BeLessThanOrEqualTo(ElevenLabsTextToSpeechClient.MaxCharacters);
            prepared.Should().MatchRegex(@"(troll|axes)$");
        }

        [Test]
        public void Should_NotTreatADecimalPointAsASentenceEnd()
        {
            var opening = "It weighs about 2.5 kilos. ";
            var filler = string.Concat(Enumerable.Repeat("x", ElevenLabsTextToSpeechClient.MaxCharacters - opening.Length - 6));
            var text = opening + filler + " is 2.5 and more words follow here";

            var prepared = ElevenLabsTextToSpeechClient.PrepareText(text);

            prepared.Should().Be("It weighs about 2.5 kilos.");
        }
    }
}
