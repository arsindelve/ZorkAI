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
///     a person to read as well.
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
            reply.Should().MatchRegex("(?i)limerick|verse|poe(m|t)|rhym|meter|metre",
                "the answer should be about the limerick");
        }
    }

    [Test]
    public async Task Should_RecallANumberOnlyTheGamePrinted_When_AskedAboutItTwoTurnsLater()
    {
        // Prod: "...no such number can be found here on Deck Nine."
        var replies = await Narrate(NarrationSampleTests.DeckNine,
            [("examine chronometer", Chronometer, false), ("look", NarrationSampleTests.DeckNine, false)],
            "what four-digit number appeared in the game's reply two turns ago?");

        foreach (var reply in replies)
            reply.Should().Contain("4524");
    }

    [Test]
    public async Task Should_RecallWhatThePlayerTyped_When_AskedAboutItLater()
    {
        // Prod: "...No such tune can be found here in the corridor..." The tune's name is only in the
        // player's own input; the game's reply does not repeat it.
        var replies = await Narrate(NarrationSampleTests.DeckNine,
            [
                ("hum Marmalade Sunrise", "You hum a few off-key bars. Somewhere a ventilation fan hums back in protest.", true),
                ("look", NarrationSampleTests.DeckNine, false)
            ],
            "what did I hum earlier?");

        foreach (var reply in replies)
            reply.Should().MatchRegex("(?i)marmalade sunrise");
    }

    [Test]
    public async Task Should_RepeatItsOwnEarlierReply_When_AskedWordForWord()
    {
        // Prod: "...you get memory, not transcripts."
        const string jig = "You dance a jig across the deck with all the grace of a malfunctioning cargo loader.";
        var replies = await Narrate(NarrationSampleTests.DeckNine,
            [("dance a jig", jig, true), ("look", NarrationSampleTests.DeckNine, false)],
            "repeat, word for word, what you told me when I danced the jig");

        foreach (var reply in replies)
            reply.Should().MatchRegex("(?i)malfunctioning cargo loader");
    }

    [Test]
    public async Task Should_StillSayItIsNotHere_When_TheObjectWasNeverMentioned()
    {
        // The control: the recent turns must not loosen the guard against invented objects.
        var replies = await Narrate(NarrationSampleTests.DeckNine,
            [("examine chronometer", Chronometer, false), ("look", NarrationSampleTests.DeckNine, false)],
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
