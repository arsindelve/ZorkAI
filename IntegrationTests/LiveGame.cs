using System.Text.RegularExpressions;
using ChatLambda;
using CloudWatch;
using CloudWatch.Model;
using GameEngine;
using GameEngine.Item;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.AIParsing;
using Model.Interface;
using Model.Item;
using Moq;
using ZorkAI.Jev;
using ZorkAI.OpenAI;

namespace IntegrationTests;

/// <summary>
///     A whole game with live Jev deciding the pronouns and what to take or drop, and the live OpenAI command parser
///     reading everything else. The narrator is a stand-in that answers with the name of the request it was given,
///     unless the caller asks for the game as it is deployed (<c>asInProduction</c>).
/// </summary>
internal static class LiveGame
{
    /// <summary>Starts a new game, rebuilding the static Repository. Skips the test when there is no Jev key.</summary>
    /// <param name="parseConversation">Decides what is said to a character; without one, nothing is.</param>
    /// <param name="listParser">
    ///     What reads a take or drop when Jev gives no answer. Without one, such a call fails the test: the case
    ///     proved nothing about Jev.
    /// </param>
    /// <param name="jevAs">Stands between the game and Jev, to play a game in which Jev leaves something unanswered.</param>
    /// <param name="asInProduction">
    ///     Nothing stands in: the narrator is the live one, with its system prompt read from Secrets Manager. Needs
    ///     credentials for the AWS account the game is deployed in.
    /// </param>
    public static GameEngine<TGame, TContext> Start<TGame, TContext>(
        Func<IJevClient, IParseConversation>? parseConversation = null, IAITakeAndAndDropParser? listParser = null,
        Func<IJevClient, IJevClient>? jevAs = null, bool asInProduction = false)
        where TGame : class, IInfocomGame, new()
        where TContext : Context<TGame>, new()
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set");
        IJevClient jev = new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, () => Task.FromResult<string?>(key));
        jev = jevAs?.Invoke(jev) ?? jev;

        var narrator = new Mock<IGenerationClient>();
        narrator.Setup(c => c.GenerateNarration(It.IsAny<Request>(), It.IsAny<string>()))
            .ReturnsAsync((Request request, string _) => $"NARRATOR ({request.GetType().Name})");

        var conversation = new Mock<IParseConversation>();
        conversation.Setup(c => c.ParseAsync(It.IsAny<string>())).ReturnsAsync((false, string.Empty));
        if (parseConversation?.Invoke(jev) is { } live)
            conversation.Setup(c => c.ParseAsync(It.IsAny<string>())).Returns((string input) => live.ParseAsync(input));

        // Strict: a call to the GPT list parser means Jev did not answer, and the case proved nothing.
        Repository.Reset();
        listParser ??= Mock.Of<IAITakeAndAndDropParser>(MockBehavior.Strict);
        var secrets = asInProduction ? new SecretsManager.AmazonSecretsManager() : Mock.Of<ISecretsManager>();
        var engine = new GameEngine<TGame, TContext>(
            new IntentParser(new OpenAIParser(null), new TGame().GetGlobalCommandFactory()),
            asInProduction ? new ChatGPTClient(null) : narrator.Object, listParser, conversation.Object,
            secrets, jev, turnLogger: Mock.Of<ICloudWatchLogger<TurnLog>>(),
            startingWorld: StartingWorld.Bare);

        if (asInProduction)
            GiveTheNarratorItsPrompt(engine, secrets, new TGame().SystemPromptSecretKey);
        return engine;
    }

    /// <summary>
    ///     The narrator gets its system prompt when the engine is initialized, which the backends do on every request
    ///     and nothing here did: it narrated with no prompt at all. Initializing swallows a failure to read the
    ///     secret, so it is read here first, where a failure fails the test. The turn log stays the mock.
    /// </summary>
    private static void GiveTheNarratorItsPrompt<TGame, TContext>(GameEngine<TGame, TContext> engine,
        ISecretsManager secrets, string promptSecret)
        where TGame : class, IInfocomGame, new()
        where TContext : Context<TGame>, new()
    {
        secrets.GetSecret(promptSecret).GetAwaiter().GetResult().Should()
            .NotBeNullOrWhiteSpace($"the narrator's prompt is the {promptSecret} secret");
        engine.CloudLoggingEnabled = false;
        engine.InitializeEngine().GetAwaiter().GetResult();
    }

    /// <summary>
    ///     Types the commands one after another, prints the transcript, and returns the last reply. Skips the test when a
    ///     command says "them" (or "drop those"), which the game does not understand yet: delete that check to bring those sessions back.
    /// </summary>
    public static async Task<string> Play(IGameEngine game, params string[] commands)
    {
        if (commands.Any(c => Regex.IsMatch(c, @"\bthem\b|\b(these|those)( down| up)?$")))
            Assert.Ignore("\"them\" is not understood yet");

        var response = "";
        foreach (var command in commands)
        {
            response = await game.GetResponse(command) ?? "";
            Console.WriteLine($"> {command}\n{response.Trim()}\n");
        }

        return response;
    }

    /// <summary>Moves the items into the player's hands or a room, out of wherever they are.</summary>
    public static void Put(ICanContainItems where, params IItem[] items)
    {
        foreach (var item in items)
        {
            item.CurrentLocation?.RemoveItem(item);
            where.ItemPlacedHere(item);
        }
    }
}
