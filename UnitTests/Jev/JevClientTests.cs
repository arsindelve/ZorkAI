using System.Net;
using System.Text;
using System.Text.Json;
using GameEngine;
using Microsoft.Extensions.Logging;
using ZorkAI.Jev;

namespace UnitTests.Jev;

[TestFixture]
public class JevClientTests
{
    [SetUp]
    public void SetUp() => Repository.Reset();

    [TearDown]
    public void TearDown() => Repository.Reset();

    /// <summary>Records every request and answers with canned JSON; no network.</summary>
    private sealed class StubHandler(string json, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        /// <summary>What the next request is answered with; a test may change it between calls.</summary>
        public HttpStatusCode Status { get; set; } = status;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request, body));
            return new HttpResponseMessage(Status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    /// <summary>Captures log lines so a test can see whether a failure reached the AI_FAILURE alarm.</summary>
    private sealed class CapturingLogger : ILogger<JevClient>
    {
        public List<(LogLevel Level, string Message)> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Add((logLevel, formatter(state, exception)));

        public bool ReportedAiFailure => Lines.Any(l => l.Level == LogLevel.Error && l.Message.StartsWith("AI_FAILURE"));
    }

    private const string Answers = """
        {"model":"jev-1.13.0","answers":{
          "is_speech":{"type":"noul","noul":0.91},
          "speaker":{"type":"choice","choice":"blather","confidence":0.97,"probabilities":{"blather":0.97,"none":0.03}}},
         "usage":{"input_tokens":286,"output_tokens":23}}
        """;

    private static readonly Dictionary<string, JevQuestion> Questions = new()
    {
        ["is_speech"] = JevQuestion.Noul("Is this speech?", "words said to a character", "anything else"),
        ["speaker"] = JevQuestion.Choice("Who says it?",
            new Dictionary<string, string> { ["blather"] = "Ensign Blather", ["none"] = "nobody" })
    };

    private static JevClient Client(StubHandler handler, string? key = "ts-key", CapturingLogger? logger = null) =>
        new(new HttpClient(handler), () => Task.FromResult(key), logger);

    [Test]
    public async Task Should_SendEveryQuestion_InOneRequest_WithTheKeyAndPinnedModel()
    {
        var handler = new StubHandler(Answers);

        await Client(handler).AskAsync("test", new { input = "blather, hello" }, Questions);

        var (request, body) = handler.Requests.Single();
        request.RequestUri!.ToString().Should().Be(JevClient.Endpoint);
        request.Headers.GetValues("Authorization").Should().Equal("Bearer ts-key");

        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        root.GetProperty("model").GetString().Should().Be(JevClient.DefaultModel);
        root.GetProperty("state").GetProperty("input").GetString().Should().Be("blather, hello");

        var noul = root.GetProperty("questions").GetProperty("is_speech");
        noul.GetProperty("type").GetString().Should().Be("noul");
        noul.GetProperty("instructions").GetString().Should().Be("Is this speech?");
        noul.GetProperty("criteria").GetProperty("true").GetString().Should().Be("words said to a character");
        noul.GetProperty("criteria").GetProperty("false").GetString().Should().Be("anything else");

        var choice = root.GetProperty("questions").GetProperty("speaker");
        choice.GetProperty("type").GetString().Should().Be("choice");
        choice.GetProperty("criteria").EnumerateObject().Select(c => c.Name).Should().Equal("blather", "none");
    }

    [Test]
    public async Task Should_SendAPlainStringState_AsAJsonString()
    {
        var handler = new StubHandler(Answers);

        await Client(handler).AskAsync("test", "Blather barks.", Questions);

        using var json = JsonDocument.Parse(handler.Requests.Single().Body);
        json.RootElement.GetProperty("state").GetString().Should().Be("Blather barks.");
    }

    [Test]
    public async Task Should_UseTheCallersModel_When_OneIsGiven()
    {
        var handler = new StubHandler(Answers);

        await Client(handler).AskAsync("test", "s", Questions, model: "jev-1.14.0");

        using var json = JsonDocument.Parse(handler.Requests.Single().Body);
        json.RootElement.GetProperty("model").GetString().Should().Be("jev-1.14.0");
    }

    [Test]
    public async Task Should_ReturnTypedAnswers_UnderTheCallersKeys()
    {
        var answers = await Client(new StubHandler(Answers)).AskAsync("test", "s", Questions);

        answers.Should().NotBeNull();
        answers!["is_speech"].Type.Should().Be("noul");
        answers["is_speech"].Noul.Should().Be(0.91);
        answers["speaker"].Choice.Should().Be("blather");
        answers["speaker"].Confidence.Should().Be(0.97);
        answers["speaker"].Probabilities.Should().Equal(new Dictionary<string, double> { ["blather"] = 0.97, ["none"] = 0.03 });
        answers["speaker"].RawJson.Should().Contain("\"probabilities\"");
    }

    [Test]
    public async Task Should_ReturnNull_AndNotCallTheApi_When_ThereIsNoKey()
    {
        var handler = new StubHandler(Answers);
        var logger = new CapturingLogger();

        var answers = await Client(handler, key: null, logger: logger).AskAsync("test", "s", Questions);

        answers.Should().BeNull();
        handler.Requests.Should().BeEmpty();
        logger.ReportedAiFailure.Should().BeFalse("no key is normal when self-hosted");
    }

    [Test]
    public async Task Should_ReportAnAiFailure_When_TheKeyLookupThrows()
    {
        var logger = new CapturingLogger();
        var client = new JevClient(new HttpClient(new StubHandler(Answers)),
            () => throw new InvalidOperationException("secret not found"), logger);

        var answers = await client.AskAsync("test", "s", Questions);

        answers.Should().BeNull();
        logger.ReportedAiFailure.Should().BeTrue("a missing secret in the cloud is a deployment fault");
    }

    [Test]
    public async Task Should_ReturnNull_AndReportTheStatus_When_TheApiReturnsAnError()
    {
        var logger = new CapturingLogger();

        var answers = await Client(new StubHandler("""{"error":"bad key"}""", HttpStatusCode.Unauthorized), logger: logger)
            .AskAsync("speaker-classifier", "s", Questions);

        answers.Should().BeNull();
        var line = logger.Lines.Single(l => l.Level == LogLevel.Error).Message;
        line.Should().StartWith("AI_FAILURE").And.Contain("feature=speaker-classifier")
            .And.Contain("model=jev-1.13.0").And.Contain("status=401").And.Contain("HTTP 401").And.Contain("bad key");
    }

    [Test]
    public async Task Should_LookUpTheKeyAgain_When_JevRejectsIt()
    {
        var lookups = 0;
        var now = DateTimeOffset.Parse("2026-12-18T12:00:00Z");
        var handler = new StubHandler(Answers, HttpStatusCode.Unauthorized);
        var client = new JevClient(new HttpClient(handler), () =>
        {
            lookups++;
            return Task.FromResult<string?>(lookups == 1 ? "revoked-key" : "rotated-key");
        }, clock: () => now);

        (await client.AskAsync("test", "s", Questions)).Should().BeNull();
        (await client.AskAsync("test", "s", Questions)).Should().BeNull();
        handler.Requests.Should().HaveCount(1, "a rejected key must not be sent again on every turn");

        now += JevClient.KeyRetryInterval;
        handler.Status = HttpStatusCode.OK;
        (await client.AskAsync("test", "s", Questions)).Should().NotBeNull();
        lookups.Should().Be(2, "a corrected or rotated secret must be picked up without recycling the Lambda");
        handler.Requests.Last().Request.Headers.GetValues("Authorization").Should().Equal("Bearer rotated-key");
    }

    [Test]
    public async Task Should_LookUpTheKeyAgain_When_ItCannotBeSentAsAHeader()
    {
        var lookups = 0;
        var now = DateTimeOffset.Parse("2026-12-18T12:00:00Z");
        var logger = new CapturingLogger();
        var client = new JevClient(new HttpClient(new StubHandler(Answers)), () =>
        {
            lookups++;
            return Task.FromResult<string?>(lookups == 1 ? "ts-\nkey" : "ts-key");
        }, logger, () => now);

        (await client.AskAsync("test", "s", Questions)).Should().BeNull();
        logger.ReportedAiFailure.Should().BeTrue();

        now += JevClient.KeyRetryInterval;
        (await client.AskAsync("test", "s", Questions)).Should().NotBeNull();
        lookups.Should().Be(2);
    }

    [Test]
    public async Task Should_ReturnNull_AndReport_When_AnAnswerIsOfTheWrongType()
    {
        var logger = new CapturingLogger();
        const string wrongType = """
            {"answers":{"is_speech":{"type":"choice","choice":"yes"},"speaker":{"type":"choice","choice":"blather"}}}
            """;

        var answers = await Client(new StubHandler(wrongType), logger: logger).AskAsync("test", "s", Questions);

        answers.Should().BeNull("a noul question needs a noul answer, or the caller reads a null Noul as 'no'");
        logger.ReportedAiFailure.Should().BeTrue();
    }

    [Test]
    public async Task Should_ReturnNull_AndReport_When_AChoiceIsNotOneOfTheOptions()
    {
        var logger = new CapturingLogger();
        const string unknownOption = """
            {"answers":{"is_speech":{"type":"noul","noul":0.5},"speaker":{"type":"choice","choice":"Blather"}}}
            """;

        var answers = await Client(new StubHandler(unknownOption), logger: logger).AskAsync("test", "s", Questions);

        answers.Should().BeNull();
        logger.ReportedAiFailure.Should().BeTrue();
    }

    [Test]
    public async Task Should_KeepTheDecision_When_AProbabilityIsNotANumber()
    {
        const string nullProbability = """
            {"answers":{"is_speech":{"type":"noul","noul":0.91},
              "speaker":{"type":"choice","choice":"blather","confidence":0.97,"probabilities":{"blather":0.97,"none":null}}}}
            """;

        var answers = await Client(new StubHandler(nullProbability)).AskAsync("test", "s", Questions);

        answers.Should().NotBeNull();
        answers!["speaker"].Choice.Should().Be("blather");
        answers["speaker"].Probabilities.Should().Equal(new Dictionary<string, double> { ["blather"] = 0.97 });
    }

    [Test]
    public async Task Should_ReturnNull_AndReport_When_AnAnswerIsMissing()
    {
        var logger = new CapturingLogger();

        var answers = await Client(new StubHandler("""{"answers":{"is_speech":{"type":"noul","noul":0.5}}}"""),
            logger: logger).AskAsync("test", "s", Questions);

        answers.Should().BeNull();
        logger.ReportedAiFailure.Should().BeTrue();
    }

    [Test]
    public async Task Should_ReturnNull_AndReport_When_AChoiceAnswerHasNoChoice()
    {
        var logger = new CapturingLogger();
        const string malformed = """
            {"answers":{"is_speech":{"type":"noul","noul":0.5},"speaker":{"type":"choice","confidence":0.9}}}
            """;

        var answers = await Client(new StubHandler(malformed), logger: logger).AskAsync("test", "s", Questions);

        answers.Should().BeNull();
        logger.ReportedAiFailure.Should().BeTrue();
    }

    [Test]
    public async Task Should_ReturnNull_WithoutAnAlarm_When_TheCallerCancels()
    {
        var logger = new CapturingLogger();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var answers = await Client(new StubHandler(Answers), logger: logger)
            .AskAsync("test", "s", Questions, cancellationToken: cancelled.Token);

        answers.Should().BeNull();
        logger.ReportedAiFailure.Should().BeFalse("the caller gave up; Jev did nothing wrong");
    }

    [Test]
    public async Task Should_ReturnNull_WithoutAnAlarm_When_TheCallerCancelsDuringTheKeyLookup()
    {
        var logger = new CapturingLogger();
        var neverAnswers = new TaskCompletionSource<string?>();
        var client = new JevClient(new HttpClient(new StubHandler(Answers)), () => neverAnswers.Task, logger);
        using var cancellation = new CancellationTokenSource();

        var asking = client.AskAsync("test", "s", Questions, cancellationToken: cancellation.Token);
        await cancellation.CancelAsync();

        // Bounded only so that a regression fails the test instead of hanging the run.
        var answers = await asking.WaitAsync(TimeSpan.FromSeconds(10));

        answers.Should().BeNull();
        logger.ReportedAiFailure.Should().BeFalse("the caller gave up; the lookup itself did not fail");
    }

    [Test]
    public async Task Should_ReportAndFallBack_When_TheKeyLookupTakesTooLong()
    {
        var logger = new CapturingLogger();
        var neverAnswers = new TaskCompletionSource<string?>();
        // A zero timeout times out a pending lookup at once, so this needs no real waiting.
        var client = new JevClient(new HttpClient(new StubHandler(Answers)), () => neverAnswers.Task, logger,
            keyLookupTimeout: TimeSpan.Zero);

        var answers = await client.AskAsync("test", "s", Questions).WaitAsync(TimeSpan.FromSeconds(10));

        answers.Should().BeNull();
        logger.ReportedAiFailure.Should().BeTrue("a secret that cannot be read in time is a fault worth knowing about");
    }

    [Test]
    public async Task Should_ReturnAnEmptyResult_AndNotCallTheApi_When_ThereAreNoQuestions()
    {
        var handler = new StubHandler(Answers);

        var answers = await Client(handler).AskAsync("test", "s", new Dictionary<string, JevQuestion>());

        answers.Should().BeEmpty();
        handler.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task Should_NotLookForTheKeyAgainStraightAway_After_ALookupFindsNone()
    {
        var lookups = 0;
        var now = DateTimeOffset.Parse("2026-12-18T12:00:00Z");
        var client = new JevClient(new HttpClient(new StubHandler(Answers)), () =>
        {
            lookups++;
            return Task.FromResult<string?>(lookups == 1 ? null : "ts-key");
        }, clock: () => now);

        (await client.AskAsync("test", "s", Questions)).Should().BeNull();
        (await client.AskAsync("test", "s", Questions)).Should().BeNull();
        lookups.Should().Be(1, "a missing secret must not cost a lookup on every turn");

        now += JevClient.KeyRetryInterval;
        (await client.AskAsync("test", "s", Questions)).Should().NotBeNull();
    }

    [Test]
    public async Task Should_LookUpTheKeyOnlyOnce_When_ItIsFound()
    {
        var lookups = 0;
        var client = new JevClient(new HttpClient(new StubHandler(Answers)), () =>
        {
            lookups++;
            return Task.FromResult<string?>("ts-key");
        });

        await client.AskAsync("test", "s", Questions);
        await client.AskAsync("test", "s", Questions);

        lookups.Should().Be(1);
    }

    [Test]
    public void Should_RefuseAChoice_WithFewerThanTwoOptions()
    {
        var act = () => JevQuestion.Choice("Who?", new Dictionary<string, string> { ["blather"] = "Blather" });

        act.Should().Throw<ArgumentException>();
    }

    [Test]
    public void Should_RefuseAScore_WithFewerThanTwoSteps()
    {
        var act = () => JevQuestion.Score("How bad?", ["bad"]);

        act.Should().Throw<ArgumentException>();
    }

    // The environment variable is process-wide; UnitTests runs with LevelOfParallelism(1), and each test
    // restores the original value.
    [TestFixture]
    public class ApiKeyProvider
    {
        private string? _original;

        [SetUp]
        public void SetUp()
        {
            Repository.Reset();
            _original = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable(JevApiKey.EnvironmentVariable, _original);
            Repository.Reset();
        }

        [Test]
        public async Task Should_PreferTheEnvironmentVariable_OverTheSecret()
        {
            Environment.SetEnvironmentVariable(JevApiKey.EnvironmentVariable, "from-env");
            var secretReads = 0;

            var key = await JevApiKey.Provider(_ => { secretReads++; return Task.FromResult("from-secret"); },
                selfHosted: false)();

            key.Should().Be("from-env");
            secretReads.Should().Be(0);
        }

        [Test]
        public async Task Should_ReadTheTypeSafeSecret_InTheCloud_When_TheVariableIsUnset()
        {
            Environment.SetEnvironmentVariable(JevApiKey.EnvironmentVariable, null);
            string? asked = null;

            var key = await JevApiKey.Provider(name => { asked = name; return Task.FromResult("from-secret"); },
                selfHosted: false)();

            key.Should().Be("from-secret");
            asked.Should().Be("TypeSafeApiKey");
        }

        [Test]
        public async Task Should_Throw_When_TheSecretIsBlank_InTheCloud()
        {
            Environment.SetEnvironmentVariable(JevApiKey.EnvironmentVariable, null);
            var lookup = JevApiKey.Provider(_ => Task.FromResult("  "), selfHosted: false);

            var act = () => lookup();

            await act.Should().ThrowAsync<InvalidOperationException>(
                "a blank secret in the cloud is a deployment fault, so it must reach the AI_FAILURE alarm");
        }

        [Test]
        public async Task Should_NotTouchAws_When_SelfHosted()
        {
            Environment.SetEnvironmentVariable(JevApiKey.EnvironmentVariable, null);
            var secretReads = 0;

            var key = await JevApiKey.Provider(_ => { secretReads++; return Task.FromResult("from-secret"); },
                selfHosted: true)();

            key.Should().BeNull();
            secretReads.Should().Be(0);
        }
    }
}
