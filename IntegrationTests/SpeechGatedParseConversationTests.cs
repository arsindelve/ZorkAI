using ChatLambda;
using Microsoft.Extensions.Logging;
using Moq;
using ZorkAI.Jev;

namespace IntegrationTests;

/// <summary>
///     The conversation baseline (<see cref="ParseConversationTests" />) through
///     <see cref="SpeechGatedParseConversation" />, with the production Floyd Lambda behind the gate, as deployed.
///     Needs <c>TYPESAFE_API_KEY</c>; skipped without it. Run it after changing the gate's question, its
///     threshold or its Jev model.
/// </summary>
[TestFixture]
[Explicit("Calls Jev and the Floyd Lambda; needs TYPESAFE_API_KEY")]
[Parallelizable(ParallelScope.Children)]
public class SpeechGatedParseConversationTests : ParseConversationTests
{
    protected override IParseConversation CreateTarget()
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set");

        return new SpeechGatedParseConversation(
            new ParseConversation(null, Mock.Of<ILogger<ParseConversation>>()),
            new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, () => Task.FromResult<string?>(key)),
            Environment.GetEnvironmentVariable("JEV_MODEL") ?? SpeechGatedParseConversation.Model);
    }
}
