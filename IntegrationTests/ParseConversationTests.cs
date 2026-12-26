using ChatLambda;
using Microsoft.Extensions.Logging;
using Moq;

namespace IntegrationTests;

[TestFixture]
[Explicit]
[Parallelizable(ParallelScope.Children)]
public class ParseConversationTests
{
    /// <summary>
    ///     The classifier under test. Defaults to production (the Floyd Lambda); subclass and override to run
    ///     every case here against another implementation, e.g. a decision model such as Jev, for a
    ///     like-for-like comparison.
    /// </summary>
    protected virtual IParseConversation CreateTarget()
    {
        return new ParseConversation(null, Mock.Of<ILogger<ParseConversation>>());
    }

    // Speech aimed at a character. The rewrite must keep the substance (keyword) and drop the addressee.
    [Test]
    [TestCase("floyd, go north", "north")]
    [TestCase("Floyd, do you like me?", "like")]
    [TestCase("floyd, pick up the key", "key")]
    [TestCase("floyd what is your favorite game", "game")]
    [TestCase("wait here, floyd", "wait")]
    [TestCase("tell floyd to wait here", "wait")]
    [TestCase("tell floyd to follow me", "follow")]
    [TestCase("ask floyd about the lab", "lab")]
    [TestCase("ask floyd for help", "help")]
    [TestCase("ask the robot what happened", "happened")]
    [TestCase("whisper to floyd that I'm scared", "scared")]
    [TestCase("say hello to floyd", "hello")]
    [TestCase("tell blather I'm sorry about the mess", "sorry")]
    [TestCase("ask the ambassador about the celery", "celery")]
    // Questions about a character go to that character, who answers in person (#628). The narrator
    // would otherwise refuse them as pointless actions ("is" parsed as a verb on Floyd).
    [TestCase("is floyd ok?", "ok")]
    [TestCase("does floyd have the key?", "key")]
    [TestCase("did floyd follow me?", "follow")]
    [TestCase("how is floyd powered?", "powered")]
    [TestCase("is floyd dead?", "dead")]
    [TestCase("does the ambassador have anything?", "anything")]
    [TestCase("is blather still here?", "here")]
    public async Task ParseConversation_IsConversational(string input, string keyword)
    {
        var result = await CreateTarget().ParseAsync(input);
        Console.WriteLine($"Input: {input}");
        Console.WriteLine($"Is Conversational: {result.isConversational}");
        Console.WriteLine($"Response: '{result.response}'");

        Assert.That(result.isConversational, Is.True, "Speech directed at a character should be conversational");
        Assert.That(result.response.ToLowerInvariant(), Does.Contain(keyword), "Rewrite should keep the substance");
        Assert.That(result.response.ToLowerInvariant(), Does.Not.StartWith("floyd"),
            "Rewrite should drop the addressee");
    }

    [Test]
    public async Task ParseConversation_Should_AddressBlatherInSecondPerson()
    {
        var result = await CreateTarget().ParseAsync("what is blather doing");

        Assert.That(result.isConversational, Is.True);
        Assert.That(result.response, Does.Match(@"(?i)\byou\b.*\bdoing\b"));
        Assert.That(result.response, Does.Not.Contain("blather").IgnoreCase);
    }

    // Social verbs aimed at a character with no quoted words still count as speech: the character
    // answers. Taken from real player inputs the production classifier rejected.
    [Test]
    [TestCase("talk to floyd", "Hello!")]
    [TestCase("talk to the robot", "Hello!")]
    [TestCase("talk to blather", "Hello!")]
    [TestCase("talk to the alien ambassador", "Hello!")]
    [TestCase("speak with the ambassador", "Hello!")]
    [TestCase("greet floyd", "Hello!")]
    [TestCase("greet blather", "Hello!")]
    [TestCase("insult Blather", "You idiot!")]
    public async Task ParseConversation_SocialVerbWithNoWords_IsConversational(string input, string expected)
    {
        var result = await CreateTarget().ParseAsync(input);
        Console.WriteLine($"Input: {input}");
        Console.WriteLine($"Is Conversational: {result.isConversational}");
        Console.WriteLine($"Response: '{result.response}'");

        Assert.That(result.isConversational, Is.True, "Talking to, greeting or insulting a character is speech");
        // A blacklist missed bare echoes such as "talk". Check the complete spoken line.
        Assert.That(result.response, Is.EqualTo(expected));
    }

    // Physical actions on a character, and ordinary commands: these must go to the command parser.
    [Test]
    [TestCase("examine floyd")]
    [TestCase("look at the robot")]
    [TestCase("give the key to floyd")]
    [TestCase("show the card to floyd")]
    [TestCase("search floyd")]
    [TestCase("turn on floyd")]
    [TestCase("follow floyd")]
    [TestCase("push floyd")]
    [TestCase("go north")]
    [TestCase("take the lamp")]
    [TestCase("inventory")]
    [TestCase("put the lamp in the trophy case")]
    [TestCase("read the sign")]
    [TestCase("tell me about this room")]
    [TestCase("I wonder where the key is")]
    public async Task ParseConversation_IsNotConversational(string input)
    {
        var result = await CreateTarget().ParseAsync(input);
        Console.WriteLine($"Input: {input}");
        Console.WriteLine($"Is Conversational: {result.isConversational}");
        Console.WriteLine($"Response: '{result.response}'");

        Assert.That(result.isConversational, Is.False, "Not speech to a character; should not be conversational");
    }

    [Test]
    public async Task ParseConversation_ReturnsNo_WhenNotCommunication()
    {
        var target = CreateTarget();
        var result = await target.ParseAsync("kick Floyd");
        Console.WriteLine($"Input: kick Floyd");
        Console.WriteLine($"Is Conversational: {result.isConversational}");
        Console.WriteLine($"Response: '{result.response}'");

        Assert.That(result.isConversational, Is.False, "Physical action should not be conversational");
        Assert.That(result.response, Is.Empty, "Response should be empty when not conversational");
    }

    [Test]
    public async Task ParseConversation_ReturnsRewrittenMessage_WhenCommunication()
    {
        var target = CreateTarget();
        var result = await target.ParseAsync("tell Floyd I love him");
        Console.WriteLine($"Input: tell Floyd I love him");
        Console.WriteLine($"Is Conversational: {result.isConversational}");
        Console.WriteLine($"Response: '{result.response}'");

        Assert.That(result.isConversational, Is.True, "Communication should be conversational");
        Assert.That(result.response, Is.Not.Empty, "Response should contain rewritten message");
    }

    [Test]
    public async Task ParseConversation_ReturnsRewrittenMessage_WhenDirectSpeech()
    {
        var target = CreateTarget();
        var result = await target.ParseAsync("Floyd, you're such a good friend!");
        Console.WriteLine($"Input: Floyd, you're such a good friend!");
        Console.WriteLine($"Is Conversational: {result.isConversational}");
        Console.WriteLine($"Response: '{result.response}'");

        Assert.That(result.isConversational, Is.True, "Direct speech should be conversational");
        Assert.That(result.response, Is.Not.Empty, "Response should contain rewritten message");
    }

    [Test]
    public async Task ParseConversation_ReturnsNo_WhenInternalState()
    {
        var target = CreateTarget();
        var result = await target.ParseAsync("I'm bored");
        Console.WriteLine($"Input: I'm bored");
        Console.WriteLine($"Is Conversational: {result.isConversational}");
        Console.WriteLine($"Response: '{result.response}'");

        Assert.That(result.isConversational, Is.False, "Internal state should not be conversational");
        Assert.That(result.response, Is.Empty, "Response should be empty when not conversational");
    }

    [Test]
    public async Task ParseConversation_ReturnsRewrittenMessage_WhenYelling()
    {
        var target = CreateTarget();
        var result = await target.ParseAsync("yell at Floyd to go slowly and be careful");
        Console.WriteLine($"Input: yell at Floyd to go slowly and be careful");
        Console.WriteLine($"Is Conversational: {result.isConversational}");
        Console.WriteLine($"Response: '{result.response}'");

        Assert.That(result.isConversational, Is.True, "Yelling instruction should be conversational");
        Assert.That(result.response, Is.Not.Empty, "Response should contain rewritten message");
    }

    [Test]
    public async Task ParseConversation_ReturnsRewrittenMessage_WhenAskingAboutTopic()
    {
        var target = CreateTarget();
        var result = await target.ParseAsync("ask ambassador about his home planet");
        Console.WriteLine($"Input: ask ambassador about his home planet");
        Console.WriteLine($"Is Conversational: {result.isConversational}");
        Console.WriteLine($"Response: '{result.response}'");

        Assert.That(result.isConversational, Is.True, "'ask [character] about [topic]' should be conversational");
        Assert.That(result.response, Is.Not.Empty, "Response should contain rewritten message about the topic");
        // "What's your home planet?" keeps the topic without the word "about".
        Assert.That(result.response, Does.Contain("home planet").IgnoreCase);
        Assert.That(result.response, Does.Not.Contain("ambassador").IgnoreCase);
    }
}
/// <summary>
///     The same cases against <see cref="LocalParseConversation" />: the direct-OpenAI (gpt-4o-mini)
///     classifier used in self-hosted play, as the OpenAI baseline alongside the production Lambda.
/// </summary>
[TestFixture]
[Explicit]
public class LocalParseConversationTests : ParseConversationTests
{
    protected override IParseConversation CreateTarget()
    {
        return new LocalParseConversation();
    }
}
