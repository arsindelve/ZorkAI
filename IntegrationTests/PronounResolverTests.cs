using System.Diagnostics;
using System.Text.RegularExpressions;
using ZorkAI.OpenAI;

namespace IntegrationTests;

/// <summary>
///     Live battery for <see cref="PronounResolver" />: each case is a previous command, the game's reply,
///     and a command with a pronoun, plus every rewrite that names the right object. It runs on
///     <see cref="AiModels.PronounResolver" />; set OPENAI_MODEL to run it on another model, which is
///     how a model change is compared before the constant moves.
/// </summary>
[TestFixture]
[Explicit]
[Parallelizable(ParallelScope.Children)]
public class PronounResolverTests
{
    [Test]
    // The four examples in the resolver's own prompt.
    [TestCase("take lamp", "Taken.", "turn it on", "turn lamp on|turn on lamp")]
    [TestCase("examine door", "The door is locked.", "open it", "open door")]
    [TestCase("look", "You see a sword and shield here.", "take them", "take sword and shield|take the sword and shield")]
    [TestCase("drop lamp", "Dropped.", "take it", "take lamp")]
    // Not in the prompt.
    [TestCase("open mailbox", "Opening the small mailbox reveals a leaflet.", "read it", "read leaflet|read the leaflet")]
    [TestCase("take the egg", "Taken.", "open it", "open egg|open the egg")]
    [TestCase("examine troll", "A nasty-looking troll, brandishing a bloody axe, blocks all passages out of the room.",
        "kill him with the sword", "kill troll with the sword|kill troll with sword|kill the troll with the sword")]
    [TestCase("read leaflet", "\"WELCOME TO ZORK! ZORK is a game of adventure, danger, and low cunning.\"", "drop it",
        "drop leaflet|drop the leaflet")]
    [TestCase("look at the painting", "A masterpiece by a neglected genius.", "take that", "take painting|take the painting")]
    [TestCase("open window", "With great effort, you open the window far enough to allow entry.", "enter it",
        "enter window|enter the window")]
    [TestCase("examine rug", "There is a large oriental rug in the center of the room.", "move it", "move rug|move the rug")]
    [TestCase("take keys", "Taken.", "unlock the door with them", "unlock the door with keys|unlock the door with the keys|unlock door with keys")]
    [TestCase("examine floyd", "Floyd is a multiple-purpose robot of the latest design.", "turn him on",
        "turn floyd on|turn on floyd")]
    [TestCase("take sword and lamp", "sword: Taken. brass lantern: Taken.", "drop them",
        "drop sword and lamp|drop sword and lantern|drop sword and brass lantern|drop the sword and lamp|drop the sword and the lamp|drop the sword and the lantern")]
    // No previous command: the referent is only in the game's reply.
    [TestCase("", "You are standing in an open field west of a white house. There is a small mailbox here.",
        "open it", "open mailbox|open the mailbox|open small mailbox|open the small mailbox")]
    public async Task ResolvesThePronoun(string lastInput, string lastResponse, string input, string accepted)
    {
        var target = new PronounResolver();

        var stopwatch = Stopwatch.StartNew();
        var rewrite = await target.ResolvePronouns(input, lastInput, lastResponse);
        stopwatch.Stop();

        Console.WriteLine($"EVAL pronoun ms={stopwatch.ElapsedMilliseconds} '{input}' -> '{rewrite}'");

        rewrite.Should().NotBeNull();
        accepted.Split('|').Select(Normalize).Should().Contain(Normalize(rewrite!));
    }

    [Test]
    // A command with no referent must come back unchanged, never with an invented object.
    [TestCase("look", "You are standing in an open field west of a white house.", "wait for it")]
    [TestCase("hello", "Nothing happens.", "do it again")]
    public async Task LeavesAnUnresolvablePronounAlone(string lastInput, string lastResponse, string input)
    {
        var target = new PronounResolver();

        var rewrite = await target.ResolvePronouns(input, lastInput, lastResponse);

        Console.WriteLine($"EVAL pronoun-none '{input}' -> '{rewrite}'");
        Normalize(rewrite ?? input).Should().Be(Normalize(input));
    }

    private static string Normalize(string text)
    {
        return Regex.Replace(text.ToLowerInvariant().Trim().TrimEnd('.', '!'), @"\s+", " ");
    }
}
