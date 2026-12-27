using System.ClientModel.Primitives;
using System.Net;
using System.Text;
using Amazon.Lambda;
using Amazon.Lambda.Model;
using ChatLambda;
using Microsoft.Extensions.Logging;
using OpenAI.Chat;
using ZorkAI.Jev;
using ZorkAI.OpenAI;

namespace UnitTests;

/// <summary>
///     Every paid model call reports to <see cref="AiCallMeter" /> before it is sent, and a meter that refuses
///     stops it from being sent at all. The integration tests' spending cap rests on this.
/// </summary>
[TestFixture]
[NonParallelizable] // the meter is process-wide
public class AiCallMeterTests
{
    // Unique to this fixture: the meter is process-wide, so it must ignore calls other tests make meanwhile.
    private const string Model = "meter-test-model";

    private sealed class RecordingMeter(bool refuse = false) : IAiCallMeter
    {
        public List<AiCall> Before { get; } = [];
        public List<(AiCall Call, int Input, int Output)> After { get; } = [];

        public void BeforeCall(AiCall call)
        {
            if (!Mine(call)) return;
            lock (Before) Before.Add(call);
            if (refuse) throw new AiCallRefusedException("over budget");
        }

        public void AfterCall(AiCall call, int inputTokens, int outputTokens)
        {
            if (!Mine(call)) return;
            lock (After) After.Add((call, inputTokens, outputTokens));
        }

        private static bool Mine(AiCall call) => call.Model is Model or "RewriteSecondPerson";
    }

    private sealed class StubHandler(string json) : HttpMessageHandler
    {
        public int Requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private const string Completion = """
        {"id":"c1","object":"chat.completion","created":1,"model":"m",
         "choices":[{"index":0,"message":{"role":"assistant","content":"Taken."},"finish_reason":"stop"}],
         "usage":{"prompt_tokens":11,"completion_tokens":7,"total_tokens":18}}
        """;

    private const string JevAnswers = """
        {"model":"m","answers":{"q":{"type":"noul","noul":0.9}},"usage":{"input_tokens":286,"output_tokens":23}}
        """;

    private static readonly Dictionary<string, JevQuestion> JevQuestions = new()
    {
        ["q"] = JevQuestion.Noul("Is this speech?", "words said to a character", "anything else")
    };

    [TearDown]
    public void TearDown() => AiCallMeter.Current = null;

    private static (ChatClient Client, StubHandler Handler) OpenAIClient(string? baseUrl = null)
    {
        var handler = new StubHandler(Completion);
        var settings = OpenAIEndpointSettings.Resolve(name => name switch
        {
            "OPEN_AI_KEY" => "test-key",
            "OPENAI_BASE_URL" => baseUrl,
            _ => null
        });
        return (settings.CreateClient(Model, new HttpClientPipelineTransport(new HttpClient(handler))), handler);
    }

    [Test]
    public async Task Should_ReportTheCallAndItsTokens_When_OpenAIAnswers()
    {
        var meter = new RecordingMeter();
        AiCallMeter.Current = meter;
        var (client, handler) = OpenAIClient();

        await client.CompleteChatAsync([new UserChatMessage("take lamp")], new ChatCompletionOptions());

        handler.Requests.Should().Be(1);
        meter.Before.Should().Equal(new AiCall(AiCallMeter.OpenAI, Model));
        meter.After.Should().Equal((new AiCall(AiCallMeter.OpenAI, Model), 11, 7));
    }

    [Test]
    public async Task Should_NotSendTheRequest_When_TheMeterRefusesAnOpenAICall()
    {
        AiCallMeter.Current = new RecordingMeter(refuse: true);
        var (client, handler) = OpenAIClient();

        var calling = () => client.CompleteChatAsync([new UserChatMessage("take lamp")], new ChatCompletionOptions());

        await calling.Should().ThrowAsync<AiCallRefusedException>();
        handler.Requests.Should().Be(0, "a refused call must cost nothing");
    }

    [Test]
    public async Task Should_NameTheProviderSelfHosted_When_TheEndpointIsCustom()
    {
        var meter = new RecordingMeter();
        AiCallMeter.Current = meter;
        var (client, _) = OpenAIClient("http://localhost:1234/v1");

        await client.CompleteChatAsync([new UserChatMessage("take lamp")], new ChatCompletionOptions());

        meter.Before.Should().Equal(new AiCall(AiCallMeter.SelfHosted, Model));
    }

    [Test]
    public async Task Should_AnswerAsBefore_When_NoMeterIsInstalled()
    {
        var (client, handler) = OpenAIClient();

        var completion = await client.CompleteChatAsync([new UserChatMessage("take lamp")], new ChatCompletionOptions());

        completion.Value.Content[0].Text.Should().Be("Taken.");
        handler.Requests.Should().Be(1);
    }

    [Test]
    public async Task Should_ReportTheCallAndItsTokens_When_JevAnswers()
    {
        var meter = new RecordingMeter();
        AiCallMeter.Current = meter;
        var handler = new StubHandler(JevAnswers);
        var jev = new JevClient(new HttpClient(handler), () => Task.FromResult<string?>("key"));

        var answers = await jev.AskAsync("meter-test", new { }, JevQuestions, Model);

        answers.Should().NotBeNull();
        meter.Before.Should().Equal(new AiCall(AiCallMeter.Jev, Model));
        meter.After.Should().Equal((new AiCall(AiCallMeter.Jev, Model), 286, 23));
    }

    [Test]
    public async Task Should_GiveNoAnswerAndRaiseNoAlarm_When_TheMeterRefusesAJevCall()
    {
        AiCallMeter.Current = new RecordingMeter(refuse: true);
        var handler = new StubHandler(JevAnswers);
        var logger = new Mock<ILogger<JevClient>>();
        var jev = new JevClient(new HttpClient(handler), () => Task.FromResult<string?>("key"), logger.Object);

        var answers = await jev.AskAsync("meter-test", new { }, JevQuestions, Model);

        answers.Should().BeNull();
        handler.Requests.Should().Be(0, "a refused call must cost nothing");
        logger.Invocations.Should().BeEmpty("a refusal is not a Jev failure, so it must not reach the AI_FAILURE alarm");
    }

    [Test]
    public async Task Should_ReportTheCall_When_TheConversationLambdaIsInvoked()
    {
        var meter = new RecordingMeter();
        AiCallMeter.Current = meter;
        var lambda = new Mock<IAmazonLambda>();
        lambda.Setup(l => l.InvokeAsync(It.IsAny<InvokeRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InvokeResponse { StatusCode = 500, Payload = new MemoryStream() });

        try
        {
            await new ParseConversation(lambda.Object, Mock.Of<ILogger<ParseConversation>>()).ParseAsync("floyd, go north");
        }
        catch (Exception)
        {
            // The canned 500 fails the parse; only the report is under test.
        }

        meter.Before.Should().Equal(new AiCall(AiCallMeter.Lambda, "RewriteSecondPerson"));
        lambda.Verify(l => l.InvokeAsync(It.IsAny<InvokeRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Should_NotInvokeTheLambda_When_TheMeterRefuses()
    {
        AiCallMeter.Current = new RecordingMeter(refuse: true);
        var lambda = new Mock<IAmazonLambda>();

        try
        {
            await new ParseConversation(lambda.Object, Mock.Of<ILogger<ParseConversation>>()).ParseAsync("floyd, go north");
        }
        catch (Exception)
        {
            // However the refusal surfaces, the Lambda must not have been called.
        }

        lambda.Verify(l => l.InvokeAsync(It.IsAny<InvokeRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
