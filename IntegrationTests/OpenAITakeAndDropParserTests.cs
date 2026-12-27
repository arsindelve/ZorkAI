using GameEngine;
using Model.Interface;
using Model.Location;
using Moq;
using OpenAI;
using ZorkAI.OpenAI;
using ZorkOne.Location;

namespace IntegrationTests;

/// <summary>
///     The GPT take/drop list parser on names of more than one word, from a room that is only a description.
///     Its cases in real game state are <c>Gpt_Take</c> and <c>Gpt_Drop</c> in <see cref="TakeDropSelectorTests" />,
///     which is where the commands this fixture used to repeat are graded now.
/// </summary>
[TestFixture]
[Explicit("Calls OpenAI: needs OPEN_AI_KEY")]
[Parallelizable(ParallelScope.Children)]
public class OpenAITakeAndDropParserTests
{
    [Test]
    [TestCase("take the ID card", "ID card")]
    [TestCase("take ID card", "ID card")]
    [TestCase("take the ID card and the key", "ID card", "key")]
    public async Task TakeCompoundNounItems(string command, params string[] nouns)
    {
        string locationDescription = """
                                     Storage Room
                                     A small storage room with metal shelves.
                                     On a shelf you see an ID card and a key.
                                     """;

        var target = new OpenAITakeAndDropListParser(null);
        var response = await target.GetListOfItemsToTake(command, locationDescription);
        response.Length.Should().Be(nouns.Length);
        foreach (var noun in nouns)
        {
            response.Any(r => r.Equals(noun, StringComparison.OrdinalIgnoreCase)).Should().BeTrue($"Expected to find '{noun}'");
        }
    }
}
