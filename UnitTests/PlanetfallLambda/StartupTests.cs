using GameEngine.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Model.Interface;
using Planetfall_Lambda;

namespace UnitTests.PlanetfallLambda;

[TestFixture]
public class StartupTests
{
    [SetUp]
    public void Setup()
    {
        _mockConfiguration = new Mock<IConfiguration>();
        _startup = new Startup(_mockConfiguration.Object);
        _mockServices = new Mock<IServiceCollection>();

        // Setup service collection to return itself for chaining
        _mockServices.Setup(s => s.Add(It.IsAny<ServiceDescriptor>()));

        // Setup application builder for chaining - simplified to avoid optional parameter issues
    }

    private Startup _startup;
    private Mock<IConfiguration> _mockConfiguration;
    private Mock<IServiceCollection> _mockServices;

    [Test]
    public void Constructor_Should_SetConfiguration()
    {
        // Arrange & Act
        var startup = new Startup(_mockConfiguration.Object);

        // Assert
        startup.Configuration.Should().Be(_mockConfiguration.Object);
    }

    [Test]
    public void ConfigureServices_Should_AddRequiredServices()
    {
        // Arrange
        var serviceCollection = new ServiceCollection();

        // Act
        _startup.ConfigureServices(serviceCollection);

        // Assert
        serviceCollection.Should().NotBeEmpty();
        serviceCollection.Any(s => s.ServiceType == typeof(ILoggerFactory)).Should().BeTrue();
    }

    [Test]
    public void ConfigureServices_Should_AddControllers()
    {
        // Arrange
        var serviceCollection = new ServiceCollection();

        // Act
        _startup.ConfigureServices(serviceCollection);

        // Assert
        serviceCollection.Should().NotBeEmpty();
    }

    [Test]
    public void ConfigureServices_Should_AddGameEngine()
    {
        // Arrange
        var serviceCollection = new ServiceCollection();

        // Act
        _startup.ConfigureServices(serviceCollection);

        // Assert
        serviceCollection.Should().NotBeEmpty();
        serviceCollection.Any(s => s.ServiceType == typeof(IGameEngine)).Should().BeTrue();
    }

    [Test]
    public void ConfigureServices_Should_AddGameEngineInitializer()
    {
        // Arrange
        var serviceCollection = new ServiceCollection();

        // Act
        _startup.ConfigureServices(serviceCollection);

        // Assert
        serviceCollection.Should().NotBeEmpty();
        // GameEngineInitializer is registered as a hosted service, not a regular service
        serviceCollection.Any(s => s.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService) && 
                                   s.ImplementationType == typeof(GameEngineInitializer)).Should().BeTrue();
    }

    [Test]
    public void HostedServices_Should_ResolveUnderScopeValidation()
    {
        // ValidateScopes is what ASP.NET Core turns on for itself when
        // ASPNETCORE_ENVIRONMENT=Development. GameEngineInitializer is a hosted service — a singleton
        // — and it injected the scoped IGameEngine, so the host threw
        //   "Cannot consume scoped service 'Model.Interface.IGameEngine' from singleton
        //    'Microsoft.Extensions.Hosting.IHostedService'"
        // at startup, and this backend could not run in Development at all. That is why the
        // containers pin Production.
        //
        // Deliberately NOT ValidateOnBuild: that validates every descriptor in the container and
        // reports eleven unrelated MVC infrastructure failures here, because AddControllers() in
        // isolation does not register everything the real host adds. This resolves only the hosted
        // services, so the test can fail for exactly one reason.
        var serviceCollection = new ServiceCollection();
        _startup.ConfigureServices(serviceCollection);

        using var provider = serviceCollection.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true });

        var resolving = () => provider.GetServices<IHostedService>().ToList();

        resolving.Should().NotThrow();
    }

    [Test]
    public void Configure_Should_HaveCorrectSignature()
    {
        // Arrange & Act
        var configureMethod = typeof(Startup).GetMethod("Configure");

        // Assert
        configureMethod.Should().NotBeNull();
        configureMethod!.GetParameters().Length.Should().Be(2);
        configureMethod.GetParameters()[0].ParameterType.Should().Be(typeof(IApplicationBuilder));
        configureMethod.GetParameters()[1].ParameterType.Should().Be(typeof(IWebHostEnvironment));
    }

    [Test]
    public void ConfigureServices_Should_HaveCorrectSignature()
    {
        // Arrange & Act
        var configureServicesMethod = typeof(Startup).GetMethod("ConfigureServices");

        // Assert
        configureServicesMethod.Should().NotBeNull();
        configureServicesMethod!.GetParameters().Length.Should().Be(1);
        configureServicesMethod.GetParameters()[0].ParameterType.Should().Be(typeof(IServiceCollection));
    }

    [Test]
    public void ConfigureServices_Should_RegisterNarratorVoiceAsSingleton()
    {
        var serviceCollection = new ServiceCollection();

        _startup.ConfigureServices(serviceCollection);

        serviceCollection.Should().ContainSingle(s => s.ServiceType == typeof(ITextToSpeechClient))
            .Which.Lifetime.Should().Be(ServiceLifetime.Singleton);
    }

    [Test]
    public void ConfigureServices_Should_GiveBlatherAndTheAmbassadorTheirOwnVoices()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();

        _startup.ConfigureServices(serviceCollection);
        using var provider = serviceCollection.BuildServiceProvider();

        var voices = provider.GetRequiredService<CharacterVoices>();
        voices.Characters.Select(c => c.Key).Should().Equal("blather", "ambassador");
        voices.Characters.Select(c => c.VoiceId).Should().NotContain(Startup.NarratorVoiceId);
    }

    [Test]
    public void CharacterVoiceCast_Should_NotIncludeFloyd_UntilHeHasAVoice()
    {
        // Floyd's lines stay with the narrator for now (no Floyd voice is good enough yet).
        Startup.CharacterVoiceCast.Should().NotContain(c => c.Key == "floyd");
    }

    [TestCase("Ensign First Class Blather swaggers in.", "blather")]
    [TestCase("The ambassador grunts a polite farewell.", "ambassador")]
    [TestCase("The alien Ambassador wheezes.", "ambassador")]
    public void CharacterVoiceCast_Should_RecogniseHowTheGameNamesEachCharacter(string text, string key)
    {
        Startup.CharacterVoiceCast.Where(c => c.NamePattern.IsMatch(text)).Select(c => c.Key)
            .Should().Equal(key);
    }
}
