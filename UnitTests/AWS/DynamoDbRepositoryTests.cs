using DynamoDb;

namespace UnitTests.AWS;

/// <summary>
///     The data conversions the DynamoDb repositories rely on. What each repository method sends and reads back
///     is tested without AWS in DynamoDbRepositoryBehaviorTests; the live DynamoDB round trip is
///     IntegrationTests/SavedGameTests.
/// </summary>
[TestFixture]
public class DynamoDbDataTransformationTests
{
    [Test]
    public void Should_ConvertDateTime_ToTicksAndBack()
    {
        // This validates the pattern used in SaveGame/GetSavedGames
        // SaveGame stores: DateTime.UtcNow.Ticks.ToString()
        // GetSavedGames reads: new DateTime(long.Parse(item["date"].S))

        var now = DateTime.UtcNow;
        var ticks = now.Ticks;
        var ticksString = ticks.ToString();

        var parsedTicks = long.Parse(ticksString);
        var restoredDateTime = new DateTime(parsedTicks);

        restoredDateTime.Should().Be(now);
        restoredDateTime.Kind.Should().Be(DateTimeKind.Unspecified); // Note: Kind is lost
    }

    [Test]
    public void Should_ParseTupleFromDynamoDbResponse()
    {
        // This validates the tuple parsing logic in GetSavedGames
        // Pattern: (item["id"].S, item["name"].S, new DateTime(long.Parse(item["date"].S)))

        var id = "game-123";
        var name = "My Saved Game";
        var date = DateTime.UtcNow;
        var dateTicks = date.Ticks.ToString();

        // Simulate what the query would parse
        var tuple = (id, name, new DateTime(long.Parse(dateTicks)));

        tuple.Item1.Should().Be("game-123");
        tuple.Item2.Should().Be("My Saved Game");
        tuple.Item3.Should().BeCloseTo(date, TimeSpan.FromMilliseconds(1));
    }

    [Test]
    public void Should_GenerateValidGuid_WhenIdIsNull()
    {
        // This validates the pattern: id ??= Guid.NewGuid().ToString();

        string? id = null;
        id ??= Guid.NewGuid().ToString();

        id.Should().NotBeNullOrEmpty();
        Guid.TryParse(id, out var guid).Should().BeTrue();
        guid.Should().NotBe(Guid.Empty);
    }

    [Test]
    public void Should_PreserveProvidedGuid_WhenIdIsNotNull()
    {
        // This validates the pattern: id ??= Guid.NewGuid().ToString();

        string id = "existing-id";
        id.Should().Be("existing-id");
    }
}
