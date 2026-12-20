using System.Text.RegularExpressions;
using GameEngine;
using GameEngine.Hints;
using GameEngine.Web;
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
        ServicesHelper.ConfigureCharacterVoices(services, CharacterVoiceCast);
    }

    /// <summary>
    ///     The characters who speak in their own voices. Only Blather and the Ambassador for now: Floyd's
    ///     lines stay with the narrator until there is a Floyd voice worth hearing - adding him is one
    ///     entry here. Anyone else in quotes (Veldina, recordings, signs) is always the narrator.
    /// </summary>
    public static readonly CharacterVoice[] CharacterVoiceCast =
    [
        new("blather", "uAbzYqkMBSR3yqMOgcm1",
            "Ensign First Class Blather, the pompous, bullying Stellar Patrol officer who hands out demerits.",
            new Regex(@"\bBlather\b")),
        new("ambassador", "gGmrA6cpTi4XbO0hbhYx",
            "The alien ambassador from Blow'k-bibben-Gordo, who speaks through a mechanical translator.",
            new Regex(@"\bambassador\b", RegexOptions.IgnoreCase))
    ];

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
