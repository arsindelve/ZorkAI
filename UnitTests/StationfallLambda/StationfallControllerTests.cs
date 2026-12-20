using Stationfall_Lambda.Controllers;
using Microsoft.Extensions.Logging;
using Model.AIGeneration;
using Model.AIGeneration.Requests;
using Model.Interface;
using Model.Web;

namespace UnitTests.StationfallLambda;

[TestFixture]
public class StationfallControllerTests
{
    [SetUp]
    public void Setup()
    {
        _mockLogger = new Mock<ILogger<StationfallController>>();
        _mockEngine = new Mock<IGameEngine>();
        _mockSessionRepository = new Mock<ISessionRepository>();
        _mockSavedGameRepository = new Mock<ISavedGameRepository>();
        _mockGenerationClient = new Mock<IGenerationClient>();

        _mockEngine.Setup(e => e.GenerationClient).Returns(_mockGenerationClient.Object);
        _mockEngine.Setup(e => e.LocationDescription).Returns("Test Location");
        _mockEngine.Setup(e => e.IntroText).Returns("Welcome to Stationfall!");
        _mockEngine.Setup(e => e.Moves).Returns(1);
        _mockEngine.Setup(e => e.TurnSequence).Returns(1);
        _mockEngine.Setup(e => e.SaveGame()).Returns("serialized game state");

        _controller = new StationfallController(
            _mockLogger.Object,
            _mockEngine.Object,
            _mockSessionRepository.Object,
            _mockSavedGameRepository.Object);
    }

    private Mock<ILogger<StationfallController>> _mockLogger;
    private Mock<IGameEngine> _mockEngine;
    private Mock<ISessionRepository> _mockSessionRepository;
    private Mock<ISavedGameRepository> _mockSavedGameRepository;
    private Mock<IGenerationClient> _mockGenerationClient;
    private StationfallController _controller;

    [TestFixture]
    public class IndexPostMethod : StationfallControllerTests
    {
        [Test]
        public async Task Should_InitializeEngine_When_Called()
        {
            // Arrange
            var request = new GameRequest("look", "test-session");
            _mockEngine.Setup(e => e.GetResponse("look")).ReturnsAsync("You are in a room.");
            _mockSessionRepository.Setup(r => r.GetSessionState("test-session", "stationfall_session"))
                .ReturnsAsync((string?)null);
            _mockSessionRepository.Setup(r =>
                    r.WriteSessionState(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            // Act
            await _controller.Index(request);

            // Assert
            _mockEngine.Verify(e => e.InitializeEngine(), Times.Once);
        }

        [Test]
        public async Task Should_GetResponse_When_ValidInput()
        {
            // Arrange
            var request = new GameRequest("north", "test-session");
            _mockEngine.Setup(e => e.GetResponse("north")).ReturnsAsync("You go north.");
            _mockSessionRepository.Setup(r => r.GetSessionState("test-session", "stationfall_session"))
                .ReturnsAsync((string?)null);
            _mockSessionRepository.Setup(r =>
                    r.WriteSessionState(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _controller.Index(request);

            // Assert
            result.Should().NotBeNull();
            _mockEngine.Verify(e => e.GetResponse("north"), Times.Once);
        }

        [Test]
        public async Task Should_RestoreSession_When_SavedSessionExists()
        {
            // Arrange
            var request = new GameRequest("look", "test-session");
            var savedData = "dGVzdCBzYXZlZCBkYXRh"; // Base64 encoded "test saved data"
            _mockEngine.Setup(e => e.GetResponse("look")).ReturnsAsync("You are in a room.");
            _mockSessionRepository.Setup(r => r.GetSessionState("test-session", "stationfall_session"))
                .ReturnsAsync(savedData);
            _mockSessionRepository.Setup(r =>
                    r.WriteSessionState(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            // Act
            await _controller.Index(request);

            // Assert
            _mockEngine.Verify(e => e.RestoreGame("test saved data"), Times.Once);
        }

        [Test]
        public async Task Should_WriteSession_When_ProcessingComplete()
        {
            // Arrange
            var request = new GameRequest("inventory", "test-session");
            _mockEngine.Setup(e => e.GetResponse("inventory")).ReturnsAsync("You are empty-handed.");
            _mockEngine.Setup(e => e.SaveGame()).Returns("serialized game state");
            _mockSessionRepository.Setup(r => r.GetSessionState("test-session", "stationfall_session"))
                .ReturnsAsync((string?)null);
            _mockSessionRepository.Setup(r =>
                    r.WriteSessionState(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            // Act
            await _controller.Index(request);

            // Assert
            _mockSessionRepository.Verify(r => r.WriteSessionState(
                "test-session",
                It.IsAny<string>(),
                "stationfall_session"), Times.Once);
        }

        [Test]
        public async Task Should_LogInputAndResponse_When_Processing()
        {
            // Arrange
            var request = new GameRequest("examine chronometer", "test-session");
            _mockEngine.Setup(e => e.GetResponse("examine chronometer")).ReturnsAsync("The chronometer reads 9:42.");
            _mockSessionRepository.Setup(r => r.GetSessionState("test-session", "stationfall_session"))
                .ReturnsAsync((string?)null);
            _mockSessionRepository.Setup(r =>
                    r.WriteSessionState(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            // Act
            await _controller.Index(request);

            // Assert
            _mockLogger.Verify(
                x => x.Log(
                    LogLevel.Information,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Request: examine chronometer")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);

            _mockLogger.Verify(
                x => x.Log(
                    LogLevel.Information,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Response: The chronometer reads 9:42.")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }
    }

    [TestFixture]
    public class RestoreGameMethod : StationfallControllerTests
    {
        [Test]
        public async Task Should_InitializeEngine_When_Called()
        {
            // Arrange
            var request = new RestoreGameRequest("session-id", "client-id", "save-id");
            _mockSavedGameRepository.Setup(r => r.GetSavedGame("save-id", "client-id", "stationfall_savegame"))
                .ReturnsAsync("dGVzdCBzYXZlZCBkYXRh"); // Base64 encoded data
            _mockEngine.Setup(e => e.GetResponse("look")).ReturnsAsync("You are here.");
            _mockGenerationClient.Setup(g => g.GenerateNarration(It.IsAny<Request>(), It.IsAny<string>()))
                .ReturnsAsync("Game restored successfully.");
            _mockSessionRepository.Setup(r =>
                    r.WriteSessionState(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            // Act
            await _controller.RestoreGame(request);

            // Assert
            _mockEngine.Verify(e => e.InitializeEngine(), Times.Once);
        }

        [Test]
        public async Task Should_ThrowException_When_SavedGameNotFound()
        {
            // Arrange
            var request = new RestoreGameRequest("session-id", "client-id", "invalid-id");
            _mockSavedGameRepository.Setup(r => r.GetSavedGame("invalid-id", "client-id", "stationfall_savegame"))
                .ReturnsAsync((string?)null);

            // Act & Assert
            var exception = await FluentActions.Invoking(() => _controller.RestoreGame(request))
                .Should().ThrowAsync<ArgumentException>();
            exception.WithMessage("Saved gamed invalid-id had empty game data");
        }

        [Test]
        public async Task Should_RestoreGameAndGenerateResponse_When_ValidSaveData()
        {
            // Arrange
            var request = new RestoreGameRequest("session-id", "client-id", "save-id");
            var savedData = "dGVzdCBzYXZlZCBkYXRh"; // Base64 encoded "test saved data"
            _mockSavedGameRepository.Setup(r => r.GetSavedGame("save-id", "client-id", "stationfall_savegame"))
                .ReturnsAsync(savedData);
            _mockEngine.Setup(e => e.GetResponse("look")).ReturnsAsync("You are in a restored location.");
            _mockGenerationClient.Setup(g => g.GenerateNarration(It.IsAny<Request>(), It.IsAny<string>()))
                .ReturnsAsync("Welcome back to Stationfall!");
            _mockSessionRepository.Setup(r =>
                    r.WriteSessionState(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _controller.RestoreGame(request);

            // Assert
            _mockEngine.Verify(e => e.RestoreGame("test saved data"), Times.Once);
            _mockEngine.Verify(e => e.GetResponse("look"), Times.Once);
            result.Should().NotBeNull();
            result.Response.Should().Contain("Welcome back to Stationfall!");
            result.Response.Should().Contain("You are in a restored location.");
        }
    }

    [TestFixture]
    public class SaveGameMethod : StationfallControllerTests
    {
        [Test]
        public async Task Should_InitializeEngine_When_Called()
        {
            // Arrange
            var request = new SaveGameRequest("session-id", "client-id", "My Save", "save-id");
            _mockSessionRepository.Setup(r => r.GetSessionState("session-id", "stationfall_session"))
                .ReturnsAsync("dGVzdCBzYXZlZCBkYXRh");
            _mockEngine.Setup(e => e.SaveGame()).Returns("game state");
            _mockEngine.Setup(e => e.GenerateSaveGameNarration()).ReturnsAsync("Game saved successfully.");
            _mockSavedGameRepository.Setup(r => r.SaveGame(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync("saved-game-id");

            // Act
            await _controller.SaveGame(request);

            // Assert
            _mockEngine.Verify(e => e.InitializeEngine(), Times.Once);
        }

        [Test]
        public async Task Should_ThrowException_When_SessionEmpty()
        {
            // Arrange
            var request = new SaveGameRequest("session-id", "client-id", "My Save", "save-id");
            _mockSessionRepository.Setup(r => r.GetSessionState("session-id", "stationfall_session"))
                .ReturnsAsync((string?)null);

            // Act & Assert
            var exception = await FluentActions.Invoking(() => _controller.SaveGame(request))
                .Should().ThrowAsync<ArgumentException>();
            exception.WithMessage("Session had empty game data before attempting save game.");
        }

        [Test]
        public async Task Should_SaveGame_When_ValidSession()
        {
            // Arrange
            var request = new SaveGameRequest("session-id", "client-id", "My Save", "save-id");
            var sessionData = "dGVzdCBzYXZlZCBkYXRh"; // Base64 encoded data
            _mockSessionRepository.Setup(r => r.GetSessionState("session-id", "stationfall_session"))
                .ReturnsAsync(sessionData);
            _mockEngine.Setup(e => e.SaveGame()).Returns("current game state");
            _mockEngine.Setup(e => e.GenerateSaveGameNarration()).ReturnsAsync("Game saved successfully.");
            _mockSavedGameRepository.Setup(r => r.SaveGame(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync("saved-game-id");

            // Act
            var result = await _controller.SaveGame(request);

            // Assert
            _mockEngine.Verify(e => e.RestoreGame("test saved data"), Times.Once);
            _mockSavedGameRepository.Verify(r => r.SaveGame(
                "save-id",
                "client-id",
                "My Save",
                It.IsAny<string>(),
                "stationfall_savegame"), Times.Once);
            _mockEngine.Verify(e => e.GenerateSaveGameNarration(), Times.Once);
            result.Should().Be("Game saved successfully.");
        }
    }

    /// <summary>
    ///     Listing and deleting saves live on <see cref="StationfallSavedGamesController" />, which takes no
    ///     engine so they never wait behind a turn for the game world.
    /// </summary>
    [TestFixture]
    public class GetAllSavedGamesMethod : StationfallControllerTests
    {
        private StationfallSavedGamesController SavedGames => new(_mockSavedGameRepository.Object);

        [Test]
        public async Task Should_DeleteFromStationfallsSaveTable_When_DeletingASave()
        {
            var result = await SavedGames.DeleteSavedGame("save1", "test-session");

            result.Should().BeOfType<Microsoft.AspNetCore.Mvc.OkResult>();
            _mockSavedGameRepository.Verify(
                r => r.DeleteSavedGameAsync("save1", "test-session", "stationfall_savegame"), Times.Once);
        }

        [Test]
        public async Task Should_ReturnOrderedSavedGames_When_GamesExist()
        {
            // Arrange
            var sessionId = "test-session";
            var savedGames = new List<(string Id, string Name, DateTime SavedOn)>
            {
                ("save1", "First Save", DateTime.Now.AddDays(-1)),
                ("save2", "Second Save", DateTime.Now)
            };
            _mockSavedGameRepository.Setup(r => r.GetSavedGames(sessionId, "stationfall_savegame"))
                .ReturnsAsync(savedGames);

            // Act
            var result = await SavedGames.GetAllSavedGames(sessionId);

            // Assert
            result.Should().HaveCount(2);
            result[0].Name.Should().Be("Second Save"); // Most recent first
            result[1].Name.Should().Be("First Save");
        }
    }

    [TestFixture]
    public class IndexGetMethod : StationfallControllerTests
    {
        [Test]
        public async Task Should_InitializeEngine_When_Called()
        {
            // Arrange
            var sessionId = "test-session";
            _mockSessionRepository.Setup(r => r.GetSessionState(sessionId, "stationfall_session"))
                .ReturnsAsync((string?)null);

            // Act
            await _controller.Index(sessionId);

            // Assert
            _mockEngine.Verify(e => e.InitializeEngine(), Times.Once);
        }

        [Test]
        public async Task Should_ReturnIntroText_When_NoSavedSession()
        {
            // Arrange
            var sessionId = "new-session";
            _mockSessionRepository.Setup(r => r.GetSessionState(sessionId, "stationfall_session"))
                .ReturnsAsync((string?)null);

            // Act
            var result = await _controller.Index(sessionId);

            // Assert
            result.Should().NotBeNull();
            result.Response.Should().Be("Welcome to Stationfall!");
        }

        [Test]
        public async Task Should_RestoreSessionAndReturnLookResponse_When_SessionExists()
        {
            // Arrange
            var sessionId = "existing-session";
            var savedData = "dGVzdCBzYXZlZCBkYXRh"; // Base64 encoded data
            _mockSessionRepository.Setup(r => r.GetSessionState(sessionId, "stationfall_session"))
                .ReturnsAsync(savedData);
            _mockEngine.Setup(e => e.GetResponse("look")).ReturnsAsync("You are on Deck Twelve.");

            // Act
            var result = await _controller.Index(sessionId);

            // Assert
            _mockEngine.Verify(e => e.RestoreGame("test saved data"), Times.Once);
            _mockEngine.Verify(e => e.GetResponse("look"), Times.Once);
            result.Should().NotBeNull();
            result.Response.Should().Be("You are on Deck Twelve.");
        }

        [Test]
        public async Task Should_ContinueTheFirstMoveFromTheIntrosClock_When_ANewSessionPlaysItsFirstTurn()
        {
            // Issue #608 (found in Planetfall; Stationfall's controller and chronometer share the
            // pattern): the intro's engine rolls 5200 and the first move's engine would roll 4500.
            SessionsAreKeptInMemory();
            EachRequestBuildsAnEngineThatRolls(5200, 4500);

            var intro = await _controller.Index("new-session");
            var firstMove = await _controller.Index(new GameRequest("wait", "new-session"));

            intro.Time.Should().Be(5200);
            // Unsaved, the intro's roll was thrown away and the first move continued from 4500: the
            // clock went backwards. The first move must continue from the time the player was shown.
            firstMove.Time.Should().Be(5200 + TicksPerTurn);
        }

        [Test]
        public async Task Should_ShowTheSameOpeningAgain_When_TheIntroIsReloadedBeforeTheFirstMove()
        {
            SessionsAreKeptInMemory();
            EachRequestBuildsAnEngineThatRolls(5200, 4500);
            _mockEngine.Setup(e => e.Moves).Returns(0);
            _mockEngine.Setup(e => e.TurnSequence).Returns(0);

            var intro = await _controller.Index("new-session");
            var reload = await _controller.Index("new-session");

            // Same clock as the first load, and still the intro rather than a "look": nothing has
            // happened yet.
            reload.Time.Should().Be(intro.Time);
            reload.Response.Should().Be("Welcome to Stationfall!");
        }

        [Test]
        public async Task Should_ReturnLookNotTheIntro_When_ReloadedAfterOnlyFreeCommands()
        {
            // Moves does not count free commands (look, inventory, score, time; issue #354), and the
            // other characters still act on those turns. So a player who has only typed free commands
            // is at Moves == 0 but is no longer at the opening. A reload must show where they are now.
            var sessionId = "existing-session";
            var savedData = "dGVzdCBzYXZlZCBkYXRh"; // Base64 encoded data
            _mockSessionRepository.Setup(r => r.GetSessionState(sessionId, "stationfall_session"))
                .ReturnsAsync(savedData);
            _mockEngine.Setup(e => e.Moves).Returns(0);
            _mockEngine.Setup(e => e.TurnSequence).Returns(2);
            _mockEngine.Setup(e => e.GetResponse("look")).ReturnsAsync("You are on Deck Twelve.");

            var result = await _controller.Index(sessionId);

            _mockEngine.Verify(e => e.GetResponse("look"), Times.Once);
            result.Response.Should().Be("You are on Deck Twelve.");
        }

        private const int TicksPerTurn = 54;

        /// <summary>
        ///     The Lambda builds a new engine for every request (it is registered scoped), and every build
        ///     rolls the chronometer's start time. This scripts that: each request takes the next roll,
        ///     a saved game carries the clock, and a turn advances it.
        /// </summary>
        private void EachRequestBuildsAnEngineThatRolls(params int[] clockRolls)
        {
            var clock = 0;
            var builds = 0;
            _mockEngine.Setup(e => e.InitializeEngine())
                .Callback(() => clock = clockRolls[builds++])
                .Returns(Task.CompletedTask);
            _mockEngine.Setup(e => e.CurrentTime).Returns(() => clock);
            _mockEngine.Setup(e => e.SaveGame()).Returns(() => $"clock={clock}");
            _mockEngine.Setup(e => e.RestoreGame(It.IsAny<string>()))
                .Callback((string state) => clock = int.Parse(state["clock=".Length..]));
            _mockEngine.Setup(e => e.GetResponse("wait"))
                .Callback(() => clock += TicksPerTurn)
                .ReturnsAsync("Time passes.");
        }

        private void SessionsAreKeptInMemory()
        {
            var sessions = new Dictionary<string, string>();
            _mockSessionRepository.Setup(r => r.GetSessionState(It.IsAny<string>(), "stationfall_session"))
                .ReturnsAsync((string id, string _) => sessions.GetValueOrDefault(id));
            _mockSessionRepository
                .Setup(r => r.WriteSessionState(It.IsAny<string>(), It.IsAny<string>(), "stationfall_session"))
                .Callback((string id, string state, string _) => sessions[id] = state)
                .Returns(Task.CompletedTask);
        }
    }

    [TestFixture]
    public class SessionTableName : StationfallControllerTests
    {
        [Test]
        public async Task Should_MatchTheTableNameTheGameDeclares()
        {
            // The controller hard-codes the session table (as every game's controller does) while the
            // engine reads StationfallGame.SessionTableName. If the two ever drift, sessions are written
            // to one table and looked up in another - the game silently restarts on every turn in prod
            // while every mock-based test still passes. Pin them together.
            var declared = new Stationfall.StationfallGame().SessionTableName;
            _mockEngine.Setup(e => e.GetResponse("look")).ReturnsAsync("You are on Deck Twelve.");
            _mockSessionRepository.Setup(r => r.GetSessionState("test-session", declared))
                .ReturnsAsync((string?)null);
            _mockSessionRepository.Setup(r =>
                    r.WriteSessionState(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            await _controller.Index(new GameRequest("look", "test-session"));

            _mockSessionRepository.Verify(
                r => r.WriteSessionState("test-session", It.IsAny<string>(), declared), Times.Once);
        }
    }
}
