using System.Net;
using System.Text;
using System.Text.Json;
using GameEngine;
using GameEngine.Web;
using Model.Interface;

namespace UnitTests.Engine;

[TestFixture]
public class JevSpeakerClassifierTests
{
    private static readonly Dictionary<string, string> Candidates = new() { ["blather"] = "Ensign Blather" };

    [SetUp]
    public void SetUp() => Repository.Reset();

    [TearDown]
    public void TearDown() => Repository.Reset();

    /// <summary>Records every request and answers with canned JSON; no network.</summary>
    private sealed class StubHandler(string json, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request, body));
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private const string TwoAnswers = """
        {"model":"jev-1.13.0","answers":{
          "q0":{"type":"choice","choice":"blather","confidence":0.97,"probabilities":{"blather":0.97,"none":0.03}},
          "q1":{"type":"choice","choice":"none","confidence":0.88,"probabilities":{"blather":0.12,"none":0.88}}}}
        """;

    private static JevSpeakerClassifier Classifier(StubHandler handler, string? key = "ts-key") =>
        new(new HttpClient(handler), () => Task.FromResult(key));

    [Test]
    public async Task Should_AskOneQuestionPerQuote_InOneRequest()
    {
        var handler = new StubHandler(TwoAnswers);

        await Classifier(handler).Classify("Blather barks, \"Move it!\" A sign reads \"Deck Nine.\"",
            ["Move it!", "Deck Nine."], Candidates);

        var (request, body) = handler.Requests.Single();
        request.RequestUri!.ToString().Should().Be(JevSpeakerClassifier.Endpoint);
        request.Headers.GetValues("Authorization").Should().Equal("Bearer ts-key");

        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        root.GetProperty("model").GetString().Should().Be(JevSpeakerClassifier.Model);
        root.GetProperty("state").GetString().Should().StartWith("Blather barks");
        var questions = root.GetProperty("questions");
        questions.EnumerateObject().Select(q => q.Name).Should().Equal("q0", "q1");
        var first = questions.GetProperty("q0");
        first.GetProperty("type").GetString().Should().Be("choice");
        first.GetProperty("instructions").GetString().Should().Contain("\"Move it!\"");
        first.GetProperty("criteria").EnumerateObject().Select(c => c.Name)
            .Should().BeEquivalentTo("blather", SpeakerVerdict.None);
    }

    [Test]
    public async Task Should_ReturnTheChoiceAndConfidence_ForEachQuote_InOrder()
    {
        var verdicts = await Classifier(new StubHandler(TwoAnswers))
            .Classify("passage", ["Move it!", "Deck Nine."], Candidates);

        verdicts.Should().Equal(new SpeakerVerdict("blather", 0.97), new SpeakerVerdict("none", 0.88));
    }

    [Test]
    public async Task Should_ReturnNull_AndNotCallTheApi_When_NoKey()
    {
        var handler = new StubHandler(TwoAnswers);

        var verdicts = await Classifier(handler, key: null).Classify("passage", ["Move it!"], Candidates);

        verdicts.Should().BeNull();
        handler.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task Should_ReturnNull_When_TheApiFails()
    {
        var verdicts = await Classifier(new StubHandler("{}", HttpStatusCode.TooManyRequests))
            .Classify("passage", ["Move it!"], Candidates);

        verdicts.Should().BeNull();
    }

    [Test]
    public async Task Should_ReturnNull_When_AnAnswerIsMissing()
    {
        var verdicts = await Classifier(new StubHandler("""{"answers":{}}"""))
            .Classify("passage", ["Move it!"], Candidates);

        verdicts.Should().BeNull();
    }

    [Test]
    public async Task Should_NotLookForTheKeyAgainStraightAway_After_ALookupFindsNone()
    {
        var lookups = 0;
        var now = DateTimeOffset.Parse("2026-12-17T12:00:00Z");
        var classifier = new JevSpeakerClassifier(new HttpClient(new StubHandler(TwoAnswers)), () =>
        {
            lookups++;
            return Task.FromResult<string?>(lookups == 1 ? null : "ts-key");
        }, clock: () => now);

        (await classifier.Classify("p", ["Move it!", "x"], Candidates)).Should().BeNull();
        (await classifier.Classify("p", ["Move it!", "x"], Candidates)).Should().BeNull();
        lookups.Should().Be(1, "a missing secret must not cost a lookup on every turn");

        now += JevSpeakerClassifier.KeyRetryInterval;
        (await classifier.Classify("p", ["Move it!", "x"], Candidates)).Should().NotBeNull();
    }
}
