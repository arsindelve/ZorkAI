using System.Reflection;
using ZorkOne;

namespace UnitTests.Engine;

/// <summary>
///     Saved games written by an earlier build must keep loading. The fixture is a real save, written before the
///     turn pipeline was refactored, by a Zork game that had taken the leaflet, held both knives in the
///     Maintenance Room and had just been asked "Do you mean the nasty knife or the rusty knife?".
///     <para>
///     Never regenerate it to make these tests pass: a save that no longer loads is the failure they exist to
///     catch. Saves name their types and properties, so renaming or moving one breaks every game in progress.
///     </para>
/// </summary>
public class SavedGameFixtureTests : EngineTestsBase
{
    private static string SavedBeforeTheRefactor()
    {
        const string name = "UnitTests.Engine.Fixtures.zork-save-with-pending-question.json";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                           ?? throw new InvalidOperationException($"Fixture {name} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Test]
    public void AnOlderSave_RestoresThePlayerAndWhatTheGameRemembers()
    {
        var target = GetTarget();

        target.RestoreGame(SavedBeforeTheRefactor());

        target.Context.CurrentLocation.Should().BeOfType<MaintenanceRoom>();
        target.Context.HasItem<Leaflet>().Should().BeTrue();
        target.Context.HasItem<NastyKnife>().Should().BeTrue();
        target.Context.HasItem<RustyKnife>().Should().BeTrue();
        target.Context.Moves.Should().Be(3);
        target.Context.LastNoun.Should().Be("knife");
        target.Context.LastInput.Should().Be("drop knife");
        target.Context.PendingDisambiguation.Should().NotBeNull();
    }

    [Test]
    public async Task AnOlderSave_StillTakesTheAnswerToItsPendingQuestion()
    {
        var target = GetTarget();
        target.RestoreGame(SavedBeforeTheRefactor());

        var response = await target.GetResponse("rusty");

        response.Should().Contain("Dropped");
        target.Context.HasItem<RustyKnife>().Should().BeFalse();
        target.Context.HasItem<NastyKnife>().Should().BeTrue();
    }
}
