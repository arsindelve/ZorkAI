using GameEngine;
using Model.Interface;
using Model.Location;
using Moq;
using OpenAI;
using ZorkAI.OpenAI;
using ZorkOne.Location;

namespace IntegrationTests;

[TestFixture]
[Explicit]
[Parallelizable(ParallelScope.Children)]
public class OpenAITakeAndDropParserTests
{
    [SetUp]
    public void Setup()
    {
        // Navigate up from the test assembly to find the solution root
        var assemblyLocation = Path.GetDirectoryName(typeof(OpenAITakeAndDropParserTests).Assembly.Location)!;
        var directory = new DirectoryInfo(assemblyLocation);

        // Walk up until we find the .env file or reach the root
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, ".env")))
        {
            directory = directory.Parent;
        }

        if (directory != null)
        {
            var resolvedPath = Path.Combine(directory.FullName, ".env");
            Console.WriteLine($"Loading .env from: {resolvedPath}");
            // NoClobber: the assembly-wide IntegrationTestSetup has already loaded the current keys;
            // a stale key in a repo-root .env must not overwrite them.
            Env.NoClobber().Load(resolvedPath);
        }
        else
        {
            Console.WriteLine("Warning: .env file not found in solution hierarchy");
        }
    }

    // The parser is shown the objects in reach, one to a line, as TakeDropListFallback shows them (the objects'
    // own names, then their other names), and answers with the names the lines start with.
    private const string MaintenanceRoomObjects = """
                                                  wrench
                                                  screwdriver
                                                  tool chest (also called tool chests, chests, chest, group of chests)
                                                  tube (also called tube of toothpaste, toothpaste tube, toothpaste)
                                                  """;

    private const string Inventory = """
                                     rope
                                     nasty knife (also called knife, nasty)
                                     brass lantern (also called lantern, lamp, light)
                                     sword (also called glamdring, orcrist, elvish)
                                     bottle (also called glass bottle)
                                     brown sack (also called sack, bag, elongated brown sack)
                                     leaflet (also called mail, booklet, pamphlet, advertisement)
                                     """;

    [Test]
    [TestCase("take the screwdriver", "screwdriver")]
    [TestCase("take all the tools but don't take the tube", "screwdriver", "wrench", "tool chest")]
    [TestCase("take the screwdriver and the wrench", "screwdriver", "wrench")]
    [TestCase("take screwdriver, wrench", "screwdriver", "wrench")]
    [TestCase("pick up everything except the tube", "screwdriver", "tool chest", "wrench")]
    [TestCase("pick up everything except the tube and the tool chests, I don't want those", "screwdriver", "wrench")]
    public async Task TakeListOfItems(string command, params string[] nouns)
    {
        var response = await new OpenAITakeAndDropListParser(null).GetListOfItemsToTake(command, MaintenanceRoomObjects);

        response.Should().BeEquivalentTo(nouns);
    }

    [Test]
    [TestCase("take the ID card", "id card")]
    [TestCase("take ID card", "id card")]
    [TestCase("take the ID card and the key", "id card", "key")]
    public async Task TakeCompoundNounItems(string command, params string[] nouns)
    {
        const string objects = """
                               id card (also called card, id)
                               key
                               """;

        var response = await new OpenAITakeAndDropListParser(null).GetListOfItemsToTake(command, objects);

        response.Should().BeEquivalentTo(nouns);
    }

    [Test]
    [TestCase("take sword", "sword")]
    [TestCase("take the sword", "sword")]
    [TestCase("take lantern", "brass lantern")]
    [TestCase("take the lantern", "brass lantern")]
    [TestCase("take lamp", "brass lantern")]
    public async Task TakeFromLivingRoom_AnswersWithTheNameTheLineStartsWith(string command, string expected)
    {
        const string objects = """
                               brass lantern (also called lantern, lamp, light)
                               sword (also called glamdring, orcrist, elvish)
                               """;

        var response = await new OpenAITakeAndDropListParser(null).GetListOfItemsToTake(command, objects);

        response.Should().Equal(expected);
    }

    [Test]
    [TestCase("take the rug", "rug")]
    [TestCase("take the spaceship", "spaceship")]
    [TestCase("take the sword and the rug", "sword", "rug")]
    public async Task GivesBackThePlayersWord_When_ItIsNotInTheList(string command, params string[] nouns)
    {
        const string objects = """
                               brass lantern (also called lantern, lamp, light)
                               sword (also called glamdring, orcrist, elvish)
                               """;

        var response = await new OpenAITakeAndDropListParser(null).GetListOfItemsToTake(command, objects);

        // "the rug" is the player's word too: the game takes the article off (issue #626).
        response.Select(name => System.Text.RegularExpressions.Regex.Replace(name, "^(a|an|the) ", ""))
            .Should().BeEquivalentTo(nouns);
    }

    [Test]
    [TestCase("drop the leaflet", "leaflet")]
    [TestCase("drop the weapons", "sword", "nasty knife")]
    [TestCase("drop the leaflet and the rope", "leaflet", "rope")]
    [TestCase("drop the sack, the knife and the rope", "brown sack", "nasty knife", "rope")]
    [TestCase("drop everything", "brown sack", "nasty knife", "rope", "brass lantern", "sword", "bottle", "leaflet")]
    [TestCase("drop all except the leaflet", "brown sack", "nasty knife", "rope", "brass lantern", "sword", "bottle")]
    public async Task DropListOfItems(string command, params string[] nouns)
    {
        var response = await new OpenAITakeAndDropListParser(null).GetListOfItemsToDrop(command, Inventory);

        response.Should().BeEquivalentTo(nouns);
    }
}
