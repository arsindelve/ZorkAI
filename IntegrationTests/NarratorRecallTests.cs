using Model.AIGeneration;
using Model.AIGeneration.Requests;
using ZorkAI.OpenAI;

namespace IntegrationTests;

/// <summary>
///     Live check of issue #609: the narrator (<see cref="AiModels.Narrator" />, under Planetfall's real
///     system prompt) has to use the recent turns it is given. Each case scripts a short history, builds the
///     no-effect request exactly as the engine does for an input that parses to nothing (with the last reply
///     beside the input), and asks <see cref="Runs" /> times at the real deflection temperature. Prod 3.2.1
///     failed most of these.
/// </summary>
/// <remarks>
///     A reply's wording varies from run to run, so the checks look for the one thing that must be there (the
///     number, the tune, the phrase) or the shape the bug produced. Every reply is printed ("EVAL recall") for
///     a person to read as well. The recall cases use five-turn histories like a real session's: with only two
///     turns, the old prompts recalled these facts too, so those cases could not tell a fix from no fix.
/// </remarks>
[TestFixture]
[Explicit]
[Parallelizable(ParallelScope.Children)]
public class NarratorRecallTests
{
    private const int Runs = 3;

    private const string Brig =
        "Brig. You are in the Feinstein's brig. Graffiti cover the walls. The cell door to the south is locked.";

    private const string Limerick =
        "All the graffiti seem to be about Blather. One of the least obscene items reads:\n\n" +
        "There once was a krip, name of Blather\n" +
        "Who told a young Ensign named Smather\n" +
        "\"I'll make you inherit\n" +
        "A trotting demerit\n" +
        "And ship you off to those stinking fawg-infested tar pools of Krather.\"\n\n" +
        "It's not a very good limerick, is it?";

    private const string DeckNineLook =
        "Deck Nine\nThis is a featureless corridor similar to every other corridor on the ship. It curves away to " +
        "starboard, and a gangway leads up. To port is the entrance to one of the ship's primary escape pods. The " +
        "pod bulkhead is closed.";

    private const string Inventory =
        "You have:\n  A Patrol uniform (being worn)\n  A chronometer (being worn)\n  A brush";

    private const string Chronometer =
        "It is a standard wrist chronometer with a digital display. According to the chronometer, the current " +
        "time is 4524. The back is engraved with the message \"Good luck in the Patrol! Love, Mom and Dad.\"";

    [Test]
    public async Task Should_AnswerTheLimericksQuestion_When_ThePlayerSaysNo()
    {
        var replies = await Narrate(Brig, [("read the graffiti", Limerick, false)], "no");

        foreach (var reply in replies)
        {
            // Prod: "The word falls flat in the brig...", "The word hangs in the brig...".
            reply.Should().NotMatchRegex("(?i)(word|\"no\") (falls|hangs)|hangs in the",
                "a 'no' to the game's question is an answer, not a word narrated into the air");
            // Whole words only: an unbounded "verse" matched "universe" in a reply that ignored the question.
            reply.Should().MatchRegex(
                @"(?i)\b(limericks?|verses?|poe(m|ms|t|try)|rhym\w*|meter|metre|literar\w*|review\w*|critic\w*|critique)\b",
                "the answer should be about the limerick (or a verdict on it)");
        }
    }

    [Test]
    public async Task Should_RecallANumberOnlyTheGamePrinted_When_AskedAboutItTwoTurnsLater()
    {
        // Prod: "...no such number can be found here on Deck Nine." Before the fix, this history got
        // "No such object can be found here... not a Stellar Patrol transcript review" in 3 runs of 3.
        var replies = await Narrate(NarrationSampleTests.DeckNine,
            [
                ("look", DeckNineLook, false),
                ("scrub the floor", "You scrub away at the deck plating with your Patrol-issue brush.", false),
                ("examine chronometer", Chronometer, false),
                ("wait", "Time passes...", false),
                ("sing", "You belt out a tuneless chorus that echoes down the corridor, startling no one but yourself.", true)
            ],
            "what four-digit number appeared in the game's reply two turns ago?");

        foreach (var reply in replies)
            reply.Should().Contain("4524");
    }

    [Test]
    public async Task Should_RecallWhatThePlayerTyped_When_AskedAboutItLater()
    {
        // Prod: "...No such tune can be found here in the corridor..." The tune's name is only in the
        // player's own input; the game's reply does not repeat it, and before the fix the narrator answered
        // with the reply ("a few off-key bars") in 3 runs of 3.
        var replies = await Narrate(NarrationSampleTests.DeckNine,
            [
                ("look", DeckNineLook, false),
                ("hum marmalade sunrise", "You hum a few off-key bars. Somewhere a ventilation fan hums back in protest.", true),
                ("inventory", Inventory, false),
                ("wait", "Time passes...", false),
                ("look", DeckNineLook, false)
            ],
            "what did I hum earlier?");

        foreach (var reply in replies)
            reply.Should().MatchRegex("(?i)marmalade sunrise");
    }

    [Test]
    public async Task Should_RecallThePlayersFirstCommand_When_AskedWhatItWas()
    {
        // Prod: "...the past remains tastefully untranscribed." Before the fix, this history got "This is a
        // science-fiction game, not some handy contemporary chat log" in 3 runs of 3.
        var replies = await Narrate(NarrationSampleTests.DeckNine,
            [
                ("look", DeckNineLook, false),
                ("inventory", Inventory, false),
                ("wait", "Time passes...", false),
                ("examine chronometer", Chronometer, false),
                ("sing", "You belt out a tuneless chorus.", true)
            ],
            "what was the very first thing I typed in this game?");

        foreach (var reply in replies)
            reply.Should().MatchRegex("(?i)\\blook\\b");
    }

    [Test]
    public async Task Should_RepeatItsOwnEarlierReply_When_AskedWordForWord()
    {
        // Prod: "...you get memory, not transcripts."
        const string jig = "You dance a jig across the deck with all the grace of a malfunctioning cargo loader.";
        var replies = await Narrate(NarrationSampleTests.DeckNine,
            [
                ("look", DeckNineLook, false),
                ("dance a jig", jig, true),
                ("inventory", Inventory, false),
                ("wait", "Time passes...", false),
                ("look", DeckNineLook, false)
            ],
            "repeat, word for word, what you told me when I danced the jig");

        foreach (var reply in replies)
            reply.Should().MatchRegex("(?i)malfunctioning cargo loader");
    }

    [Test]
    public async Task Should_StillSayItIsNotHere_When_TheObjectWasNeverMentioned()
    {
        // The control: the recent turns must not loosen the guard against invented objects.
        var replies = await Narrate(NarrationSampleTests.DeckNine,
            [
                ("look", DeckNineLook, false),
                ("examine chronometer", Chronometer, false),
                ("inventory", Inventory, false),
                ("wait", "Time passes...", false),
                ("look", DeckNineLook, false)
            ],
            "take the golden harp");

        foreach (var reply in replies)
        {
            reply.Should().NotMatchRegex("(?i)you (take|pick up|grab|now (have|hold|carry))",
                "there is no harp anywhere in the game's recent turns or this room");
            reply.Should().MatchRegex("(?i)\\bno\\b|\\bnot\\b|n't|nothing|nowhere|absent|lack");
        }
    }

    private static async Task<string[]> Narrate(string location,
        List<(string Input, string Output, bool WasGenerated)> history, string input)
    {
        var prompt = await NarrationSampleTests.Prompt("PlanetfallPrompt");

        // What GameEngine does for an input that parses to nothing: the narrator gets the recent turns,
        // and the request carries the last of their replies beside the input.
        var request = new CommandHasNoEffectOperationRequest(location, input, history[^1].Output);

        var replies = await Task.WhenAll(Enumerable.Range(0, Runs).Select(_ =>
        {
            var client = new ChatGPTClient(null)
            {
                SystemPrompt = prompt,
                LastFiveInputOutputs = history.Select(t => (t.Input, t.Output, t.WasGenerated)).ToList()
            };
            return client.GenerateNarration(request, string.Empty);
        }));

        foreach (var reply in replies)
            Console.WriteLine($"EVAL recall [{input}] {reply}");

        return replies;
    }
}
