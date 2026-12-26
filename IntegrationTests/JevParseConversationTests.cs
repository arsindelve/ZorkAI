using ChatLambda;
using Microsoft.Extensions.Logging;
using Moq;
using ZorkAI.Jev;

namespace IntegrationTests;

/// <summary>
///     The conversation baseline (<see cref="ParseConversationTests" />) through
///     <see cref="JevGatedParseConversation" />, with the production Floyd Lambda behind the gate, as deployed.
///     Needs <c>TYPESAFE_API_KEY</c>; skipped without it. Run it after changing the gate's question, its
///     threshold or its Jev model.
/// </summary>
[TestFixture]
[Explicit("Calls Jev and the Floyd Lambda; needs TYPESAFE_API_KEY")]
[Parallelizable(ParallelScope.Children)]
public class JevGatedParseConversationTests : ParseConversationTests
{
    protected override IParseConversation CreateTarget() =>
        WithJev(new ParseConversation(null, Mock.Of<ILogger<ParseConversation>>()));

    internal static IParseConversation WithJev(IParseConversation inner)
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set");

        return new JevGatedParseConversation(inner,
            new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, () => Task.FromResult<string?>(key)),
            Environment.GetEnvironmentVariable("JEV_MODEL") ?? JevGatedParseConversation.Model);
    }
}

[TestFixture]
[Explicit("Calls Jev and the configured self-hosted classifier")]
[Parallelizable(ParallelScope.Children)]
public class JevGatedLocalParseConversationTests : ParseConversationTests
{
    protected override IParseConversation CreateTarget() =>
        JevGatedParseConversationTests.WithJev(new LocalParseConversation());
}
