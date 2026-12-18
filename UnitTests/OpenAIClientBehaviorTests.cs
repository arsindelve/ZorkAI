using Microsoft.Extensions.Logging;
using Model.AIGeneration.Requests;
using Model.Hints;
using Model.Intent;
using Model.Movement;
using OpenAI.Chat;
using ZorkAI.OpenAI;

namespace UnitTests;

[TestFixture]
public class ChatGPTClientBehaviorTests
{
    [Test]
    public async Task GenerateNarration_WhenDisabled_ReturnsFallbackWithoutCallingOpenAI()
    {
        var completion = new Mock<IChatCompletionClient>();
        var target = new ChatGPTClient(null, completion.Object) { IsDisabled = true };

        var result = await target.GenerateNarration(new EmptyRequest(), string.Empty);

        result.Should().Be("This action or command has no effect on the game. ");
        completion.VerifyNoOtherCalls();
    }

    [Test]
    public async Task GenerateNarration_BuildsContextAndInvokesCallback()
    {
        IReadOnlyList<ChatMessage>? messages = null;
        ChatCompletionOptions? options = null;
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.IsAny<ChatCompletionOptions>()))
            .Callback<IReadOnlyList<ChatMessage>, ChatCompletionOptions>((m, o) =>
            {
                messages = m;
                options = o;
            })
            .ReturnsAsync("A dry narrator response.");
        var generated = false;
        var target = new ChatGPTClient(null, completion.Object)
        {
            SystemPrompt = "Narrate.",
            LastFiveInputOutputs = [("look", "A room.", false), ("north", "You move.", false)],
            OnGenerate = () => generated = true
        };

        var result = await target.GenerateNarration(new CannotGoThatWayRequest("Kitchen", "west"), " Stay terse.");

        result.Should().Be("A dry narrator response.");
        generated.Should().BeTrue();
        messages.Should().HaveCount(3);
        MessageText(messages![0]).Should().Contain("Narrate. Stay terse.");
        MessageText(messages[1]).Should().Contain("Turn 1 - player: look")
            .And.Contain("Turn 1 - game: A room.")
            .And.Contain("Turn 2 - player: north")
            .And.Contain("Turn 2 - game: You move.");
        options!.Temperature.Should().Be(0.4f);
    }

    // Issue #609: the history went out newest first, unnumbered, as "the player's last five interactions
    // with the narrator" - so "two turns ago" and "the previous reply" were ambiguous, engine text was
    // passed off as the narrator's, and nothing said the turns could be used to answer the player.
    [Test]
    public async Task GenerateNarration_Should_ListTheRecentTurnsOldestFirstAndNumbered()
    {
        IReadOnlyList<ChatMessage>? messages = null;
        var completion = CompletionCapturing(m => messages = m);
        var target = new ChatGPTClient(null, completion.Object)
        {
            SystemPrompt = "Narrate.",
            LastFiveInputOutputs =
            [
                ("read the graffiti", "It's not a very good limerick, is it?", false),
                ("examine chronometer", "It is a standard wrist chronometer. The time is 4524.", false),
                ("dance a jig", "You dance a jig, to no applause.", true)
            ]
        };

        await target.GenerateNarration(new CommandHasNoEffectOperationRequest("Brig", "no"), string.Empty);

        var history = MessageText(messages![1]);
        history.Should().Contain("oldest first");
        history.Should().Contain("Turn 3 is the most recent");
        history.Should().ContainAll(
            "Turn 1 - player: read the graffiti",
            "Turn 1 - game: It's not a very good limerick, is it?",
            "Turn 2 - player: examine chronometer",
            "Turn 2 - game: It is a standard wrist chronometer. The time is 4524.",
            "Turn 3 - player: dance a jig",
            "Turn 3 - game: You dance a jig, to no applause.");
        history.IndexOf("Turn 1 - player", StringComparison.Ordinal).Should()
            .BeLessThan(history.IndexOf("Turn 2 - player", StringComparison.Ordinal));
        history.IndexOf("Turn 2 - player", StringComparison.Ordinal).Should()
            .BeLessThan(history.IndexOf("Turn 3 - player", StringComparison.Ordinal));
    }

    [Test]
    public async Task GenerateNarration_Should_SayTheRecentTurnsArePartOfTheGame_When_ThePlayerAsksAboutThem()
    {
        // The prod system prompts tell the narrator to remind a player who mentions "contemporary ideas"
        // that this is a fantasy / science-fiction game. A recall question ("repeat what you told me")
        // was caught by it: "you get memory, not transcripts". The history message is the place to say
        // these turns are in the game, whatever the system prompt says.
        IReadOnlyList<ChatMessage>? messages = null;
        var completion = CompletionCapturing(m => messages = m);
        var target = new ChatGPTClient(null, completion.Object)
        {
            LastFiveInputOutputs = [("look", "A room.", false)]
        };

        await target.GenerateNarration(new CommandHasNoEffectOperationRequest("Brig", "what did I just do?"),
            string.Empty);

        MessageText(messages![1]).Should().Contain("not an out-of-game question");
    }

    [Test]
    public async Task GenerateNarration_Should_SendNoHistoryMessage_When_ThereAreNoTurnsYet()
    {
        IReadOnlyList<ChatMessage>? messages = null;
        var completion = CompletionCapturing(m => messages = m);
        var target = new ChatGPTClient(null, completion.Object) { SystemPrompt = "Narrate." };

        await target.GenerateNarration(new CommandHasNoEffectOperationRequest("Brig", "no"), string.Empty);

        messages.Should().HaveCount(2, "an empty 'recent turns' list would only tell the model the game just began");
        messages![1].Should().BeOfType<UserChatMessage>();
    }

    [Test]
    public async Task GenerateNarration_WhenProviderIsSilent_ReturnsNarratorFallback()
    {
        var completion = CompletionReturning(string.Empty);
        var target = new ChatGPTClient(null, completion.Object);

        var result = await target.GenerateNarration(new EmptyRequest(), string.Empty);

        result.Should().Be("The narrator is silent. ");
    }

    [Test]
    public async Task GenerateNarration_NormalizesQuotes()
    {
        // gpt-5.4 (the narrator since gpt-4o retired) writes typographic apostrophes in about one reply
        // in five; gpt-4o wrote plain ASCII, which is what the rest of the game's text is.
        var completion = CompletionReturning("You can’t go that way. “Up” is not an option.");
        var target = new ChatGPTClient(null, completion.Object);

        var result = await target.GenerateNarration(new EmptyRequest(), string.Empty);

        result.Should().Be("You can't go that way. \"Up\" is not an option.");
    }

    [Test]
    public async Task GenerateNarration_Should_StripMarkdownEmphasis_When_TheModelBoldsOrItalicizesAnAnswer()
    {
        // Issue #609's live run: once the narrator answered from the recent turns, about one reply in six
        // bolded or italicized the answer ("It was **4524**", "the *Feinstein*"). No client renders
        // markdown, so the player saw the asterisks.
        var completion = CompletionReturning("It was **4524**. Even the *Feinstein* is impressed, Ensign 7*3.");
        var target = new ChatGPTClient(null, completion.Object);

        var result = await target.GenerateNarration(new EmptyRequest(), string.Empty);

        result.Should().Be("It was 4524. Even the Feinstein is impressed, Ensign 7*3.");
    }

    [Test]
    public async Task GenerateCompanionSpeech_WhenCompanionFails_FallsBackAndNormalizesQuotes()
    {
        var narrator = CompletionReturning("“Careful,” Floyd says.");
        var companion = new Mock<IChatCompletionClient>();
        companion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.IsAny<ChatCompletionOptions>()))
            .ThrowsAsync(new InvalidOperationException("model unavailable"));
        var target = new ChatGPTClient(Mock.Of<ILogger>(), narrator.Object, companion.Object);

        var result = await target.GenerateCompanionSpeech(new CompanionRequest("React.", "You are Floyd."));

        result.Should().Be("\"Careful,\" Floyd says.");
        companion.Verify(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
            It.IsAny<ChatCompletionOptions>()), Times.Once);
        narrator.Verify(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
            It.IsAny<ChatCompletionOptions>()), Times.Once);
    }

    // NormalizeQuotes is the client's output-sanitizing step: the model likes to emit typographic
    // quotes, which then leak into a game whose text is otherwise plain ASCII. Merged in from the
    // former standalone ChatGPTClientTests.
    [Test]
    public void NormalizeQuotes_ConvertsCurlyDoubleQuotes_ToStraight()
    {
        var input = "Floyd points. “This one is broken.”";
        ChatGPTClient.NormalizeQuotes(input).Should().Be("Floyd points. \"This one is broken.\"");
    }

    [Test]
    public void NormalizeQuotes_ConvertsCurlyApostrophes_ToStraight()
    {
        ChatGPTClient.NormalizeQuotes("Floyd’s gears feel creaky.")
            .Should().Be("Floyd's gears feel creaky.");
    }

    // Replies seen in issue #609's live run, plus asterisks that are not markup.
    [TestCase("It was **4524**.", "It was 4524.")]
    [TestCase("Earlier, you hummed **\"marmalade sunrise.\"** A stirring performance.",
        "Earlier, you hummed \"marmalade sunrise.\" A stirring performance.")]
    [TestCase("for the corridors of the *Feinstein*, if not", "for the corridors of the Feinstein, if not")]
    [TestCase("Rank: Ensign 7*3 * 2.", "Rank: Ensign 7*3 * 2.")]
    [TestCase("No markup here.", "No markup here.")]
    public void StripMarkdownEmphasis_KeepsTheWordsAndDropsTheMarkers(string input, string expected)
    {
        ChatGPTClient.StripMarkdownEmphasis(input).Should().Be(expected);
    }

    [Test]
    public void NormalizeQuotes_LeavesStraightQuotesUntouched()
    {
        const string already = "Floyd asks, \"What's that?\"";
        ChatGPTClient.NormalizeQuotes(already).Should().Be(already);
    }

    private static Mock<IChatCompletionClient> CompletionCapturing(Action<IReadOnlyList<ChatMessage>> capture)
    {
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.IsAny<ChatCompletionOptions>()))
            .Callback<IReadOnlyList<ChatMessage>, ChatCompletionOptions>((m, _) => capture(m))
            .ReturnsAsync("A dry narrator response.");
        return completion;
    }

    private static Mock<IChatCompletionClient> CompletionReturning(string response)
    {
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.IsAny<ChatCompletionOptions>()))
            .ReturnsAsync(response);
        return completion;
    }

    private static string MessageText(ChatMessage message) => message.Content[0].Text;
}

[TestFixture]
public class PronounResolverBehaviorTests
{
    [Test]
    public async Task ResolvePronouns_SkipsProvider_WhenThereIsNoPronoun()
    {
        var completion = new Mock<IChatCompletionClient>();
        var target = new PronounResolver(null, completion.Object);

        var result = await target.ResolvePronouns("take lamp", "look", "A lamp is here.");

        result.Should().BeNull();
        completion.VerifyNoOtherCalls();
    }

    [Test]
    public async Task ResolvePronouns_SkipsProvider_WhenThereIsNoContext()
    {
        var completion = new Mock<IChatCompletionClient>();
        var target = new PronounResolver(null, completion.Object);

        var result = await target.ResolvePronouns("take it", null, "  ");

        result.Should().BeNull();
        completion.VerifyNoOtherCalls();
    }

    [Test]
    public async Task ResolvePronouns_BuildsContextAndCleansProviderResponse()
    {
        IReadOnlyList<ChatMessage>? messages = null;
        ChatCompletionOptions? options = null;
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.IsAny<ChatCompletionOptions>()))
            .Callback<IReadOnlyList<ChatMessage>, ChatCompletionOptions>((m, o) =>
            {
                messages = m;
                options = o;
            })
            .ReturnsAsync("  \"turn brass lamp on\"  ");
        var target = new PronounResolver(null, completion.Object);

        var result = await target.ResolvePronouns("turn it on", "take brass lamp", "Taken.");

        result.Should().Be("turn brass lamp on");
        MessageText(messages![1]).Should().Contain("Last player command: \"take brass lamp\"")
            .And.Contain("Game response: \"Taken.\"")
            .And.Contain("Current command: turn it on");
        options!.Temperature.Should().Be(0f);
    }

    [Test]
    public async Task ResolvePronouns_WhenProviderFails_ReturnsNull()
    {
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.IsAny<ChatCompletionOptions>()))
            .ThrowsAsync(new InvalidOperationException("offline"));
        var target = new PronounResolver(Mock.Of<ILogger>(), completion.Object);

        var result = await target.ResolvePronouns("open it", "examine door", "It is locked.");

        result.Should().BeNull();
    }

    private static string MessageText(ChatMessage message) => message.Content[0].Text;
}

[TestFixture]
public class OpenAIParsingBehaviorTests
{
    [Test]
    public async Task Parser_ConvertsStructuredJsonResponseToIntent()
    {
        // The parser now consumes an OpenAI Structured Output (strict JSON) instead of pseudo-XML tags,
        // so the model returns a ParsedIntent-shaped object; the parser must still resolve it to the
        // correct engine intent.
        var completion = CompletionReturning(
            "{\"intent\":\"move\",\"verb\":\"walk\",\"nouns\":[],\"preposition\":null," +
            "\"direction\":\"north\"}");
        var target = new OpenAIParser(null, completion.Object);

        var result = await target.AskTheAIParser("head north", "A corridor", "session");

        result.Should().BeOfType<MoveIntent>().Which.Direction.Should().Be(Direction.N);
    }

    [Test]
    public async Task Parser_WhenTheServerRejectsTheJsonSchemaFormat_RetriesWithoutItAndStillParses()
    {
        // Self-hosted OpenAI-compatible servers (issue #383) may reject a json_schema response format
        // outright. The parser must retry once without it - as OpenAITakeAndDropListParser does - rather
        // than throw, and the free-form reply then arrives wrapped in code fences.
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.Is<ChatCompletionOptions>(o => o.ResponseFormat != null)))
            .ThrowsAsync(new InvalidOperationException("response_format json_schema is not supported"));
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.Is<ChatCompletionOptions>(o => o.ResponseFormat == null)))
            .ReturnsAsync("```json\n{\"intent\":\"move\",\"verb\":\"walk\",\"nouns\":[],\"preposition\":null," +
                          "\"direction\":\"north\"}\n```");
        var target = new OpenAIParser(null, completion.Object);

        var result = await target.AskTheAIParser("head north", "A corridor", "session");

        result.Should().BeOfType<MoveIntent>().Which.Direction.Should().Be(Direction.N);
    }

    [Test]
    public async Task Parser_ToleratesProseAndCodeFencesAroundTheJson()
    {
        // A local model that honours the format can still wrap the object in fences and chatter.
        var completion = CompletionReturning(
            "Here is the parse:\n```json\n{\"intent\":\"move\",\"verb\":\"walk\",\"nouns\":[]," +
            "\"preposition\":null,\"direction\":\"north\"}\n```");
        var target = new OpenAIParser(null, completion.Object);

        var result = await target.AskTheAIParser("head north", "A corridor", "session");

        result.Should().BeOfType<MoveIntent>().Which.Direction.Should().Be(Direction.N);
    }

    [Test]
    public async Task TakeAndDropParser_DeserializesItemsAndBuildsTheCorrectPrompt()
    {
        IReadOnlyList<ChatMessage>? messages = null;
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.IsAny<ChatCompletionOptions>()))
            .Callback<IReadOnlyList<ChatMessage>, ChatCompletionOptions>((m, _) => messages = m)
            .ReturnsAsync("{\"items\":[\"brass lantern\",\"sword\"]}");
        var target = new OpenAITakeAndDropListParser(null, completion.Object);

        var result = await target.GetListOfItemsToTake("grab both", "A brass lantern and sword are here.");

        result.Should().Equal("brass lantern", "sword");
        messages.Should().ContainSingle();
        messages![0].Content[0].Text.Should().Contain("A brass lantern and sword are here.")
            .And.Contain("grab both");
    }

    [Test]
    public async Task TakeAndDropParser_WhenItemsAreMissing_ReturnsEmptyList()
    {
        var target = new OpenAITakeAndDropListParser(null, CompletionReturning("{}").Object);

        var result = await target.GetListOfItemsToDrop("drop nothing", "Empty");

        result.Should().BeEmpty();
    }

    private static Mock<IChatCompletionClient> CompletionCapturing(Action<IReadOnlyList<ChatMessage>> capture)
    {
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.IsAny<ChatCompletionOptions>()))
            .Callback<IReadOnlyList<ChatMessage>, ChatCompletionOptions>((m, _) => capture(m))
            .ReturnsAsync("A dry narrator response.");
        return completion;
    }

    private static Mock<IChatCompletionClient> CompletionReturning(string response)
    {
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.IsAny<ChatCompletionOptions>()))
            .ReturnsAsync(response);
        return completion;
    }
}

[TestFixture]
public class OpenAiHintOracleBehaviorTests
{
    private static readonly HintPersona Persona = new("Be dry.", "Testfall");

    [Test]
    public async Task Answer_PutsTheStaticKnowledgeFirst_AndThePlayerLast()
    {
        IReadOnlyList<ChatMessage>? messages = null;
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(),
                It.IsAny<ChatCompletionOptions>()))
            .Callback<IReadOnlyList<ChatMessage>, ChatCompletionOptions>((m, _) => messages = m)
            .ReturnsAsync("  Look at the ladder.  ");
        var target = new OpenAiHintOracle(null, completion.Object);

        var result = await target.Answer("THE BIBLE", Persona, "Location: the rift",
            [new HintExchange("Where next?", "Look around.")], "How do I cross?");

        result.Should().Be("Look at the ladder.");
        var system = messages![0].Content[0].Text;
        system.Should().StartWith("Be dry.");
        system.Should().Contain(OpenAiHintOracle.Brief);
        system.Should().Contain("GAME KNOWLEDGE: Testfall");
        system.Should().EndWith("THE BIBLE"); // the cacheable prefix holds nothing about this player
        system.Should().NotContain("the rift");

        var user = messages[1].Content[0].Text;
        user.Should().Contain("Location: the rift");
        user.Should().Contain("PLAYER: Where next?").And.Contain("YOU: Look around.");
        user.Should().Contain("How do I cross?");
        user.IndexOf("SITUATION", StringComparison.Ordinal).Should().BeLessThan(user.IndexOf("How do I cross?", StringComparison.Ordinal));
    }

    [Test]
    public async Task Answer_AnEmptyQuestion_IsTheHintButton()
    {
        IReadOnlyList<ChatMessage>? messages = null;
        var completion = new Mock<IChatCompletionClient>();
        completion.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(), It.IsAny<ChatCompletionOptions>()))
            .Callback<IReadOnlyList<ChatMessage>, ChatCompletionOptions>((m, _) => messages = m)
            .ReturnsAsync("A nudge.");

        await new OpenAiHintOracle(null, completion.Object).Answer("B", Persona, "S", [], "");

        messages![1].Content[0].Text.Should().Contain("pressed the hint button");
        messages[1].Content[0].Text.Should().Contain("first thing they have asked");
    }

    [Test]
    public async Task Answer_FailsClosed()
    {
        var failing = new Mock<IChatCompletionClient>();
        failing.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(), It.IsAny<ChatCompletionOptions>()))
            .ThrowsAsync(new InvalidOperationException("boom"));
        (await new OpenAiHintOracle(Mock.Of<ILogger>(), failing.Object) { RetryDelay = TimeSpan.Zero }
            .Answer("B", Persona, "S", [], "q")).Should().BeNull();
        failing.Verify(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(), It.IsAny<ChatCompletionOptions>()),
            Times.Exactly(2)); // one retry, then decline

        var flaky = new Mock<IChatCompletionClient>();
        flaky.SetupSequence(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(), It.IsAny<ChatCompletionOptions>()))
            .ThrowsAsync(new InvalidOperationException("429"))
            .ReturnsAsync("A nudge.");
        (await new OpenAiHintOracle(Mock.Of<ILogger>(), flaky.Object) { RetryDelay = TimeSpan.Zero }
            .Answer("B", Persona, "S", [], "q")).Should().Be("A nudge."); // the retry can succeed

        var empty = new Mock<IChatCompletionClient>();
        empty.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(), It.IsAny<ChatCompletionOptions>()))
            .ReturnsAsync("   ");
        (await new OpenAiHintOracle(null, empty.Object).Answer("B", Persona, "S", [], "q")).Should().BeNull();
    }
}

[TestFixture]
public class AiFailureReportingTests
{
    /// <summary>Keeps every log entry, so a test can read what was reported.</summary>
    public sealed class ListLogger : ILogger
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception), exception));
    }

    [Test]
    public void Report_Should_LogOneErrorLine_WithTheMarkerFeatureAndModel()
    {
        var logger = new ListLogger();
        var failure = new InvalidOperationException("The model `gpt-4` does not exist (model_not_found)");

        AiFailure.Report(logger, "narrator", "gpt-4", failure);

        var entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Message.Should().StartWith("AI_FAILURE feature=narrator model=gpt-4 status=none");
        entry.Message.Should().Contain("model_not_found");
        entry.Exception.Should().BeSameAs(failure);
    }

    [Test]
    public async Task ReportingClient_Should_ReportAFailedCall_AndRethrowIt()
    {
        var logger = new ListLogger();
        var inner = new Mock<IChatCompletionClient>();
        var failure = new HttpRequestException("model_not_found");
        inner.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(), It.IsAny<ChatCompletionOptions>()))
            .ThrowsAsync(failure);
        var target = new ReportingChatCompletionClient(inner.Object, "OpenAIParser", "gpt-4o", () => logger);

        var act = () => target.CompleteChatAsync([new UserChatMessage("go north")], new ChatCompletionOptions());

        (await act.Should().ThrowAsync<HttpRequestException>()).Which.Should().BeSameAs(failure);
        logger.Entries.Should().ContainSingle()
            .Which.Message.Should().StartWith("AI_FAILURE feature=OpenAIParser model=gpt-4o");
    }

    [Test]
    public async Task ReportingClient_Should_ReportNothing_When_TheCallSucceeds()
    {
        var logger = new ListLogger();
        var inner = new Mock<IChatCompletionClient>();
        inner.Setup(c => c.CompleteChatAsync(It.IsAny<IReadOnlyList<ChatMessage>>(), It.IsAny<ChatCompletionOptions>()))
            .ReturnsAsync("North of House");
        var target = new ReportingChatCompletionClient(inner.Object, "OpenAIParser", "gpt-4o", () => logger);

        (await target.CompleteChatAsync([new UserChatMessage("go north")], new ChatCompletionOptions()))
            .Should().Be("North of House");
        logger.Entries.Should().BeEmpty();
    }
}
