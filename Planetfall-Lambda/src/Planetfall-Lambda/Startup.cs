using GameEngine;
using GameEngine.Hints;
using GameEngine.Web;
using Microsoft.AspNetCore.Mvc.Controllers;
using Model.Hints;
using Model.Interface;
using Planetfall;
using ZorkAI.OpenAI;

namespace Planetfall_Lambda;

public class Startup
{
    public Startup(IConfiguration configuration)
    {
        Configuration = configuration;
    }

    public IConfiguration Configuration { get; }

    // This method gets called by the runtime. Use this method to add services to the container
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddLogging();
        services.AddControllers();
        services.AddEndpointsApiExplorer();

        ServicesHelper.ConfigureGameEngine<PlanetfallGame, PlanetfallContext>(services);

        // Hint subsystem (v1: Planetfall, all-OpenAI). Stateless: the hint conversation is supplied by
        // the client on each request, so there's no server-side memory to register.
        services.AddScoped<IHintOracle>(sp => new OpenAiHintOracle(sp.GetService<ILogger<OpenAiHintOracle>>()));

        // Register the hosted service that will initialize GameEngine asynchronously
        services.AddHostedService<GameEngineInitializer>();
        ServicesHelper.ConfigureCommonServices(services);
        ServicesHelper.ConfigureNarratorVoice(services, NarratorVoiceId);
    }

    /// <summary>
    ///     The ElevenLabs voice designed for the Planetfall narrator ("Planetfall" in the ElevenLabs
    ///     workspace): a science-fiction voice-over in the manner of a starship's opening log. Fixed
    ///     server-side so callers cannot pick a voice.
    /// </summary>
    public const string NarratorVoiceId = "bynkJjGO3XvpmECPin0z";

    // This method gets called by the runtime. Use this method to configure the HTTP request pipeline
    public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
    {
        app.UseCors(b => b
            .AllowAnyOrigin()
            .AllowAnyMethod()
            .AllowAnyHeader());
        app.UseHttpsRedirection();
        app.UseRouting();

        // One game request at a time in this process, from building the engine to writing the response:
        // the game world (Repository) is static, so requests from different sessions in flight together
        // would share it. Controller actions only - they are what build an engine - so "/" never queues
        // behind a slow turn; and not a controller marked [DoesNotUseTheGameWorld] (narration, the saved-game
        // list), which takes no engine, so a slow voice call never holds up a turn. Uncontended under
        // Lambda, which sends one request at a time. See GameWorldLock.
        app.Use((context, next) =>
        {
            var endpoint = context.GetEndpoint();
            var usesTheGameWorld = endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>() is not null
                                   && endpoint.Metadata.GetMetadata<DoesNotUseTheGameWorldAttribute>() is null;

            return usesTheGameWorld
                ? GameWorldLock.RunExclusiveAsync(() => next(context), context.RequestAborted)
                : next(context);
        });

        app.UseEndpoints(endpoints =>
        {
            endpoints.MapControllers();
            endpoints.MapGet("/",
                async context =>
                {
                    await context.Response.WriteAsync("Welcome to running ASP.NET Core on AWS Lambda");
                });
        });
    }
}
