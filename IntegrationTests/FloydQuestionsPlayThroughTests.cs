using ChatLambda;
using GameEngine;
using Microsoft.Extensions.Logging.Abstractions;
using Model.Interface;
using Moq;
using Planetfall;
using Planetfall.Item.Kalamontee.Mech.FloydPart;
using ZorkAI.Jev;

namespace IntegrationTests;

/// <summary>
///     Questions about Floyd typed into the whole game, as deployed: the real narrator, Jev and the Floyd Lambda
///     (#628). Alive and here, Floyd answers them himself; dead, his body gives the fixed mourning line; elsewhere,
///     the game says he isn't here. The replies are generated, so the checks are on who answered, not the wording.
/// </summary>
[TestFixture]
[Explicit("Calls OpenAI, Jev and the Floyd Lambda; needs TYPESAFE_API_KEY and OPEN_AI_KEY")]
[NonParallelizable] // every case rebuilds the static Repository
public class FloydQuestionsPlayThroughTests
{
    private static readonly string[] NarratorRefusals = ["pointless", "decide not to", "don't bother", "abandon it"];

    private static readonly string[] Questions =
    [
        "is floyd ok?", "does floyd have the key?", "what is floyd holding?", "did floyd follow me?",
        "how is floyd powered?", "what is floyd doing?", "is floyd dead?"
    ];

    [Test]
    [TestCaseSource(nameof(Questions))]
    public async Task FloydAliveAndHere_AnswersHimself(string question)
    {
        var (game, floyd) = Start();
        Here(game, floyd);
        game.Context.RegisterActor(floyd);

        var reply = await Ask(game, question);

        Assert.That(reply, Does.Contain("Floyd").And.Contain("\""), "Floyd should answer in his own words");
        foreach (var refusal in NarratorRefusals)
            Assert.That(reply, Does.Not.Contain(refusal).IgnoreCase, "The narrator refused the question as an action");
    }

    [Test]
    [TestCaseSource(nameof(Questions))]
    public async Task FloydDeadAndHere_GivesTheMourningLine(string question)
    {
        var (game, floyd) = Start();
        Here(game, floyd);
        floyd.HasDied = true;

        var reply = await Ask(game, question);

        Assert.That(reply, Does.Contain("Floyd lies still and silent, and no answer comes."));
    }

    [Test]
    [TestCaseSource(nameof(Questions))]
    public async Task FloydElsewhere_IsNotHere(string question)
    {
        var (game, floyd) = Start();
        floyd.CurrentLocation?.RemoveItem(floyd);
        floyd.HasEverBeenOn = true; // the player knows him, but he is somewhere else

        var reply = await Ask(game, question);

        Assert.That(reply, Does.Match(@"(?i)\b(isn't|is not|not) here\b"));
    }

    private static (GameEngine<PlanetfallGame, PlanetfallContext> game, Floyd floyd) Start()
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(key))
            Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set");
        var jev = new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, () => Task.FromResult<string?>(key));
        var conversation = new JevGatedParseConversation(
            new ParseConversation(null, NullLogger<ParseConversation>.Instance), jev);

        Repository.Reset();
        var game = new GameEngine<PlanetfallGame, PlanetfallContext>(
            NullLogger<GameEngine<PlanetfallGame, PlanetfallContext>>.Instance,
            Mock.Of<ISecretsManager>(), conversation, jev);
        return (game, Repository.GetItem<Floyd>());
    }

    /// <summary>Puts Floyd, already awake, in the player's room.</summary>
    private static void Here(IGameEngine game, Floyd floyd)
    {
        floyd.CurrentLocation?.RemoveItem(floyd);
        ((ICanContainItems)game.Context.CurrentLocation).ItemPlacedHere(floyd);
        floyd.IsOn = true;
        floyd.HasEverBeenOn = true;
        floyd.HasAwardedActivationPoints = true;
        floyd.TurnOnCountdown = 0;
    }

    private static async Task<string> Ask(IGameEngine game, string question)
    {
        var reply = (await game.GetResponse(question) ?? "").Trim();
        Console.WriteLine($"> {question}\n{reply}\n");
        return reply;
    }
}
