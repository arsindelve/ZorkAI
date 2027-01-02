using ChatLambda;
using Microsoft.Extensions.Logging;
using Model.Interface;
using ZorkAI.Jev;
using ZorkAI.OpenAI;

namespace GameEngine;

/// <summary>
///     Makes the engine the web backends and the console run: an OpenAI narrator, the OpenAI command parser and
///     pronoun resolver, and the OpenAI take/drop list parser. This is the one place that picks them; the engine
///     itself only knows the interfaces.
/// </summary>
public static class GameEngineBuilder
{
    /// <param name="logger">Where the engine and its AI clients log.</param>
    /// <param name="secretsManager">Reads the game's prompts and keys.</param>
    /// <param name="parseConversation">Finds who the player is talking to.</param>
    /// <param name="jevClient">
    ///     Jev, for pronoun resolution and for choosing what take/drop commands mean; null leaves both to GPT.
    /// </param>
    public static GameEngine<TGame, TContext> WithOpenAI<TGame, TContext>(
        ILogger<GameEngine<TGame, TContext>>? logger,
        ISecretsManager secretsManager,
        IParseConversation parseConversation,
        IJevClient? jevClient = null)
        where TGame : IInfocomGame, new()
        where TContext : class, IContext, new()
    {
        parseConversation.Logger = logger;

        var parser = new IntentParser(new OpenAIParser(logger), new PronounResolver(logger),
            new TGame().GetGlobalCommandFactory(), logger);

        return new GameEngine<TGame, TContext>(parser, new ChatGPTClient(logger),
            new OpenAITakeAndDropListParser(logger), parseConversation, secretsManager, jevClient, logger)
        {
            Runtime = Runtime.Web
        };
    }
}
