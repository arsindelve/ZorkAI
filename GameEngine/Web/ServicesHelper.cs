using Amazon;
using Amazon.Lambda;
using ChatLambda;
using DynamoDb;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Model.AIGeneration;
using Model.Interface;
using SecretsManager;
using ZorkAI.Jev;
using ZorkAI.OpenAI;

namespace GameEngine.Web;

public static class ServicesHelper
{
    /// <summary>
    ///     Registers the services every game backend shares. In cloud mode this is the AWS stack that
    ///     has always been here. In self-hosted mode (issue #383) each AWS dependency is swapped for a
    ///     local one, so a backend can run with no AWS account, no OpenAI key and no network beyond the
    ///     configured model endpoint — the same de-clouding the console got, moved to the one place all
    ///     four Lambdas compose from.
    ///     <para>
    ///     The switch is <see cref="SelfHostedMode.IsEnabled" /> — one explicit ZORKAI_SELF_HOSTED
    ///     opt-in, never inferred from the AI endpoint variables. See <see cref="SelfHostedMode" /> for
    ///     why: a deployed Lambda pointed at an LLM gateway must not silently move player sessions off
    ///     DynamoDB. Read here, in a composition root, and never inside the engine.
    ///     </para>
    /// </summary>
    public static void ConfigureCommonServices(IServiceCollection services)
    {
        if (SelfHostedMode.IsEnabled)
        {
            // File-backed state instead of DynamoDB. Singleton/scoped lifetimes deliberately match the
            // cloud registrations below so nothing else in the container has to care which mode it is.
            services.AddSingleton<ISessionRepository>(_ => new FileSessionRepository());
            services.AddScoped<ISavedGameRepository>(_ => new FileSavedGameRepository());
            services.AddScoped<ISecretsManager, LocalSecretsManager>();

            // Registered by type, and the NullLogger default is fine: GameEngine's constructor
            // assigns parseConversation.Logger itself, so injecting one here would be overwritten
            // before the classifier ever runs.
            services.AddScoped<IParseConversation, LocalParseConversation>();
        }
        else
        {
            services.AddSingleton<ISessionRepository, DynamoDbSessionRepository>();
            services.AddScoped<ISavedGameRepository, DynamoDbSavedGameRepository>();
            services.AddScoped<ISecretsManager, AmazonSecretsManager>();
            services.AddScoped<IParseConversation, ParseConversation>();

            // Only registered in cloud mode: this is the client for the Floyd LangGraph function. In
            // self-hosted mode the companions resolve their backend through CompanionChatFactory
            // instead, which needs no Lambda client — registering one here would just hand the AWS SDK
            // a reason to go looking for credentials that do not exist.
            services.AddSingleton<IAmazonLambda>(_ => new AmazonLambdaClient(RegionEndpoint.USEast1));
        }

        // Endpoint-agnostic: ChatGPTClient resolves its endpoint and model through
        // OpenAIEndpointSettings, so the same registration serves the real OpenAI API and any
        // OpenAI-compatible server.
        //
        // Built by factory, not by type. ChatGPTClient's constructor takes the NON-generic ILogger,
        // which the container never registers (only ILogger<T>), so AddScoped<IGenerationClient,
        // ChatGPTClient>() could never actually be constructed: "No constructor for type
        // 'ZorkAI.OpenAI.ChatGPTClient' can be instantiated using services from the service
        // container". That stayed invisible because nothing resolves IGenerationClient from DI — the
        // engine news up its own — but ValidateOnBuild, which ASP.NET Core turns on under
        // ASPNETCORE_ENVIRONMENT=Development, validates every descriptor and killed host startup.
        services.AddScoped<IGenerationClient>(sp =>
            new ChatGPTClient(sp.GetService<ILogger<ChatGPTClient>>()));

        ConfigureJev(services);
    }

    /// <summary>
    ///     Registers the shared <see cref="IJevClient" /> every Jev-backed feature uses. A singleton, so its
    ///     <see cref="HttpClient" /> and resolved key last across requests. The key comes from
    ///     <see cref="JevApiKey.EnvironmentVariable" /> and, in cloud mode only, the
    ///     <see cref="JevApiKey.SecretName" /> secret: self-hosted mode must not reach for AWS, and its
    ///     <see cref="LocalSecretsManager" /> answers with a prompt for any secret name, which would be sent
    ///     to TypeSafe as the key. With no key every Jev feature falls back to its non-Jev path.
    /// </summary>
    /// <param name="services">The container to register in.</param>
    /// <param name="getSecret">
    ///     Reads a secret by name; null for <see cref="AmazonSecretsManager" />. Tests pass a fake to prove
    ///     which mode reads the secret, without touching AWS.
    /// </param>
    public static void ConfigureJev(IServiceCollection services, Func<string, Task<string>>? getSecret = null)
    {
        var selfHosted = SelfHostedMode.IsEnabled;
        getSecret ??= name => new AmazonSecretsManager().GetSecret(name);

        services.AddSingleton<IJevClient>(sp => new JevClient(
            // Short: a player's turn is waiting. A caller that needs less passes its own cancellation.
            new HttpClient { Timeout = TimeSpan.FromSeconds(5) },
            JevApiKey.Provider(getSecret, selfHosted),
            sp.GetService<ILogger<JevClient>>()));
    }

    /// <summary>
    ///     Registers the narrator voice (ElevenLabs text-to-speech) for a game whose web client offers it.
    ///     <para>
    ///     The key comes from <c>ELEVENLABS_API_KEY</c> first, then, in cloud mode only, from the
    ///     <see cref="ElevenLabsTextToSpeechClient.ApiKeySecretName" /> secret. Self-hosted mode must not
    ///     fall through to its <see cref="LocalSecretsManager" />: that returns the narrator's system prompt
    ///     for any secret name, which would be sent to ElevenLabs as the API key. Without a key the
    ///     endpoint simply reports narration as unavailable and the game stays silent.
    ///     </para>
    /// </summary>
    public static void ConfigureNarratorVoice(IServiceCollection services, string voiceId)
    {
        var selfHosted = SelfHostedMode.IsEnabled;

        services.AddSingleton<ITextToSpeechClient>(sp => new ElevenLabsTextToSpeechClient(
            new HttpClient { Timeout = TimeSpan.FromSeconds(15) },
            async () =>
            {
                var fromEnvironment =
                    Environment.GetEnvironmentVariable(ElevenLabsTextToSpeechClient.ApiKeyEnvironmentVariable);
                if (!string.IsNullOrWhiteSpace(fromEnvironment) || selfHosted)
                    return fromEnvironment;

                return await new AmazonSecretsManager().GetSecret(ElevenLabsTextToSpeechClient.ApiKeySecretName);
            },
            voiceId,
            sp.GetService<ILogger<ElevenLabsTextToSpeechClient>>()));
    }

    /// <summary>
    ///     Registers character voices for a game whose narrator voice is already configured (see
    ///     <see cref="ConfigureNarratorVoice" />): the given characters' quoted lines are spoken in their own
    ///     voices, decided by <see cref="JevSpeakerClassifier" />.
    ///     <para>
    ///     The TypeSafe key comes from <c>TYPESAFE_API_KEY</c> first, then, in cloud mode only, from the
    ///     <see cref="JevSpeakerClassifier.ApiKeySecretName" /> secret (self-hosted mode's secrets manager
    ///     answers every name with the narrator prompt, so it must not be asked). Without a key every
    ///     turn is read by the narrator, as before.
    ///     </para>
    /// </summary>
    public static void ConfigureCharacterVoices(IServiceCollection services, params CharacterVoice[] characters)
    {
        var selfHosted = SelfHostedMode.IsEnabled;

        services.AddSingleton<ISpeakerClassifier>(sp => new JevSpeakerClassifier(
            // Short: the narrate request is waiting, and CharacterVoices gives up sooner anyway.
            new HttpClient { Timeout = TimeSpan.FromSeconds(5) },
            async () =>
            {
                var fromEnvironment = Environment.GetEnvironmentVariable(JevSpeakerClassifier.ApiKeyEnvironmentVariable);
                if (!string.IsNullOrWhiteSpace(fromEnvironment) || selfHosted)
                    return fromEnvironment;

                return await new AmazonSecretsManager().GetSecret(JevSpeakerClassifier.ApiKeySecretName);
            },
            sp.GetService<ILogger<JevSpeakerClassifier>>()));

        services.AddSingleton(sp => new CharacterVoices(characters,
            sp.GetRequiredService<ISpeakerClassifier>(),
            sp.GetService<ILogger<CharacterVoices>>()));
    }

    /// <summary>
    ///     Registers a game's engine, wiring <c>CloudLoggingEnabled</c> from the self-hosted setting.
    ///     <para>
    ///     Each Startup used to register the engine by type — <c>AddScoped&lt;IGameEngine,
    ///     GameEngine&lt;X, Y&gt;&gt;()</c> — which leaves the flag at its default of true, so a
    ///     backend with no AWS would still spin through CloudWatch credential retries on every
    ///     <c>InitializeEngine</c>. Registering through a factory is the only way to set a property the
    ///     constructor does not take. The engine is built explicitly rather than via
    ///     <c>ActivatorUtilities</c> because <c>GameEngine</c> has two public constructors and we want
    ///     the three-argument one chosen deterministically, not by whatever else happens to be
    ///     registered.
    ///     </para>
    /// </summary>
    public static void ConfigureGameEngine<TGame, TContext>(IServiceCollection services)
        where TGame : IInfocomGame, new()
        where TContext : class, IContext, new()
    {
        var cloudLoggingEnabled = !SelfHostedMode.IsEnabled;

        services.AddScoped<IGameEngine>(sp => new GameEngine<TGame, TContext>(
            sp.GetRequiredService<ILogger<GameEngine<TGame, TContext>>>(),
            sp.GetRequiredService<ISecretsManager>(),
            sp.GetRequiredService<IParseConversation>())
        {
            CloudLoggingEnabled = cloudLoggingEnabled
        });
    }
}
