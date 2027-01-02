using System.Reflection;
using GameEngine;
using GameEngine.Location;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Interface;
using Model.Item;
using Model.Location;
using Moq;
using Planetfall;
using ZorkAI.Jev;
using ZorkAI.OpenAI;
using ZorkOne;

namespace IntegrationTests.Outcomes;

public enum Game
{
    Zork,
    Planetfall
}

/// <summary>
///     A game for the outcome tests: the live command parser, live Jev, and the live GPT list parser behind it. A
///     test puts the player somewhere, types what a player would, and checks where things ended up, not what the
///     parser answered: a parse can be valid and still have nothing in the engine to act on it.
/// </summary>
internal static class LiveWorld
{
    /// <param name="jevSilent">Jev gives no answer to anything, so every decision goes to its fallback.</param>
    public static (IGameEngine Engine, IContext Context) Start(Game game, bool jevSilent = false)
    {
        Func<IJevClient, IJevClient>? jevAs = jevSilent ? _ => new SilentJev() : null;
        var listParser = new OpenAITakeAndDropListParser(null);
        IGameEngine engine = game switch
        {
            Game.Zork => LiveGame.Start<ZorkI, ZorkIContext>(listParser: listParser, jevAs: jevAs),
            _ => LiveGame.Start<PlanetfallGame, PlanetfallContext>(listParser: listParser, jevAs: jevAs)
        };

        // Every room is built now. A room puts its own things in place when it is first built, so one first looked
        // at halfway through a test would take back whatever the test had put in the player's hands. The starting
        // room waits for InitializeEngine, which nothing here calls.
        engine.Context!.CurrentLocation.Init();
        foreach (var room in RoomTypes(game))
            Room(room);

        // A bare world has not started its clocks, so the first turn would find the player starving and asleep
        // on their feet. Start them as a new game does.
        if (engine.Context is PlanetfallContext planetfall)
        {
            planetfall.HungerNotifications.Initialize(planetfall.CurrentTime);
            planetfall.SleepNotifications.Initialize(planetfall.CurrentTime);
        }

        return (engine, engine.Context!);
    }

    /// <summary>Puts these things in the player's hands, out of wherever they are.</summary>
    public static void Hold(IContext context, params IItem[] items) => LiveGame.Put(context, items);

    /// <summary>Puts these things on the floor of the room the player is in.</summary>
    public static void PutHere(IContext context, params IItem[] items) =>
        LiveGame.Put((ICanContainItems)context.CurrentLocation, items);

    /// <summary>What the player holds, by type name, in order.</summary>
    public static string[] Held(IContext context) => context.Items.Select(i => i.GetType().Name).Order().ToArray();

    /// <summary>The room of this type, made the way the game makes it.</summary>
    public static ILocation Room(Type type) =>
        (ILocation)typeof(Repository).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m is { Name: nameof(Repository.GetLocation), IsGenericMethodDefinition: true })
            .MakeGenericMethod(type).Invoke(null, null)!;

    /// <summary>The item of this type, made the way the game makes it.</summary>
    public static IItem Item(Type type) =>
        (IItem)typeof(Repository).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m is { Name: nameof(Repository.GetItem), IsGenericMethodDefinition: true } &&
                         m.GetParameters().Length == 0)
            .MakeGenericMethod(type).Invoke(null, null)!;

    /// <summary>Stands the player in the room, with a light if it is dark there.</summary>
    public static void StandIn(IContext context, Game game, Type room)
    {
        context.CurrentLocation = Room(room);
        if (!context.ItIsDarkHere)
            return;

        IItem light = game == Game.Zork
            ? Repository.GetItem<ZorkOne.Item.Lantern>()
            : Repository.GetItem<Planetfall.Item.Lawanda.Lab.Lamp>();
        ((IAmALightSourceThatTurnsOnAndOff)light).IsOn = true;
        LiveGame.Put(context, light);
    }

    /// <summary>Every room type of the game.</summary>
    public static IEnumerable<Type> RoomTypes(Game game) =>
        (game == Game.Zork ? typeof(ZorkI) : typeof(PlanetfallGame)).Assembly.GetTypes()
        .Where(type => type is { IsClass: true, IsAbstract: false, IsGenericType: false } &&
                       type.IsSubclassOf(typeof(LocationBase)))
        .OrderBy(type => type.FullName);

    /// <summary>A context of the game's own kind, for reading its map before any engine exists.</summary>
    public static IContext BareContext(Game game) =>
        game == Game.Zork ? new ZorkIContext() : new PlanetfallContext();

    /// <summary>A narrator for moves made without an engine: it says which request it was given.</summary>
    public static IGenerationClient Narrator()
    {
        var narrator = new Mock<IGenerationClient>();
        narrator.Setup(c => c.GenerateNarration(It.IsAny<Request>(), It.IsAny<string>()))
            .ReturnsAsync((Request request, string _) => $"NARRATOR ({request.GetType().Name})");
        return narrator.Object;
    }
}

/// <summary>Jev with nothing to say: every question comes back unanswered.</summary>
internal sealed class SilentJev : IJevClient
{
    public Task<IReadOnlyDictionary<string, JevAnswer>?> AskAsync(string feature, object input,
        IReadOnlyDictionary<string, JevQuestion> questions, string? model = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, JevAnswer>?>(null);
}
