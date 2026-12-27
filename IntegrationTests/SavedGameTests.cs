using DynamoDb;

namespace IntegrationTests;

/// <summary>
///     The one live check of DynamoDB: a saved game written, overwritten, listed, read back and deleted in the
///     real <c>zork_savegame</c> table, under a session id made up for the run so nothing of a player's is
///     touched and nothing is left behind. Calls no model. What each repository method sends and reads is
///     tested without AWS in <c>UnitTests/AWS/DynamoDbRepositoryBehaviorTests</c>.
/// </summary>
[TestFixture]
[Explicit("Writes to DynamoDB in the delve account")]
public class SavedGameTests
{
    private const string Table = "zork_savegame";

    [Test]
    public async Task Should_SaveOverwriteListReadAndDeleteAGame()
    {
        var session = "integration-test-" + Guid.NewGuid();
        var name = "round trip " + Guid.NewGuid();
        var target = new DynamoDbSavedGameRepository();
        var id = await target.SaveGame(null, session, name, "GameEngine Data", Table);

        try
        {
            id.Should().NotBeEmpty();
            (await target.GetSavedGame(id, session, Table)).Should().Be("GameEngine Data");

            (await target.SaveGame(id, session, name, "GameEngine Data #2", Table)).Should().Be(id);
            (await target.GetSavedGame(id, session, Table)).Should().Be("GameEngine Data #2");

            var games = await target.GetSavedGames(session, Table);
            games.Should().ContainSingle("overwriting must not add a second game").Which.Name.Should().Be(name);
        }
        finally
        {
            await target.DeleteSavedGameAsync(id, session, Table);
        }

        (await target.GetSavedGames(session, Table)).Should().BeEmpty();
    }
}
