using GameEngine;
using Model.Interface;
using Model.Location;
using Moq;
using ZorkAI.OpenAI;

namespace IntegrationTests.Parser;

/// <summary>
///     The live command parser (<see cref="AiModels.CommandParser" />) on commands real players typed, each
///     in the room it makes sense in: one call a case. <see cref="OpenAIParserTests" /> holds the commands we
///     thought of; these are the ones players did, with their spelling and their manners. See
///     <c>Parser/README.md</c> for where they came from and how far to trust the labels.
/// </summary>
[TestFixture]
[Explicit("Calls the live OpenAI command parser: one call a case")]
[Parallelizable(ParallelScope.Children)]
public class ParserRealInputTests
{
    private static readonly Dictionary<string, string> Rooms = new();

    public static IEnumerable<TestCaseData> Cases() =>
        ParserCorpus.Cases.Select(c => new TestCaseData(c).SetName(c.Id).SetCategory(c.Category));

    /// <summary>Each room's description, as the parser is given it. Built once, before the cases run side by side.</summary>
    [OneTimeSetUp]
    public void DescribeTheRooms()
    {
        foreach (var room in ParserCorpus.Cases.Select(ParserCorpus.RoomType).Distinct())
        {
            Repository.Reset();
            var location = (ILocation)Activator.CreateInstance(room!)!;
            location.Init();
            Rooms[room!.Name] = location.GetDescription(Mock.Of<IContext>());
        }

        Repository.Reset();
    }

    [TestCaseSource(nameof(Cases))]
    public async Task ParsesWhatThePlayerTyped(ParserCase expected)
    {
        var intent = await new OpenAIParser(null).AskTheAIParser(expected.Input, Rooms[expected.Room], string.Empty);

        Console.WriteLine($"EVAL parser [{expected.Category}] '{expected.Input}' -> {intent.Message?.Replace("\n", " ")}");

        ParserCorpus.Problems(expected, intent.Message).Should().BeEmpty($"'{expected.Input}' was parsed as: {intent.Message}");
    }
}
