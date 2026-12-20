using GameEngine;
using Model.Interface;
using Model.Intent;
using ZorkOne;
using ZorkOne.GlobalCommand;

namespace UnitTests.Pronouns;

/// <summary>
///     The engine with Jev deciding pronouns (issue #612): the decision replaces the GPT resolver and the last-noun
///     substitution, and the old path still runs when Jev gives no answer.
/// </summary>
public class PronounEngineTests : EngineTestsBase
{
    private RecordingParser _parser = null!;

    private GameEngine<ZorkI, ZorkIContext> InLivingRoomAfterExaminingTheLamp(FakeJev jev)
    {
        _parser = new RecordingParser();
        var target = GetTarget(_parser, jev);
        target.Context.CurrentLocation = Repository.GetLocation<LivingRoom>();
        target.Context.LastNoun = "lantern";
        target.Context.LastInput = "examine lantern";
        target.Context.LastResponse = "The lamp is turned off. ";
        return target;
    }

    [Test]
    public async Task LeavesAnIdiomAsTyped_InsteadOfPuttingTheLastNounIntoIt()
    {
        var target = InLivingRoomAfterExaminingTheLamp(FakeJev.Answering("lantern", 0.95, gameThing: 0.05));

        await target.GetResponse("ha, I knew it");

        _parser.Parsed.Should().Contain("ha, I knew it").And.NotContain(p => p.Contains("lantern"));
        target.Context.LastInput.Should().Be("ha, I knew it");
        _parser.GptCalls.Should().Be(0);
    }

    [Test]
    public async Task ReplacesThePronoun_WithTheObjectJevNames()
    {
        var target = InLivingRoomAfterExaminingTheLamp(FakeJev.Answering("sword", 0.95, gameThing: 0.95));

        await target.GetResponse("take it");

        target.Context.LastInput.Should().Be("take sword");
        target.Context.HasItem<Sword>().Should().BeTrue();
        _parser.GptCalls.Should().Be(0);
    }

    [Test]
    public async Task AsksWhichItem_When_JevIsUnsure_AndTakesTheAnswer()
    {
        var target = InLivingRoomAfterExaminingTheLamp(FakeJev.Answering("sword", 0.5, gameThing: 0.95));

        var question = await target.GetResponse("take it");
        question.Should().Contain("What item are you referring to?");
        target.Context.PendingClarificationCommand.Should().Be("take it");

        await target.GetResponse("sword");
        target.Context.HasItem<Sword>().Should().BeTrue();
    }

    [Test]
    public async Task SaysItDoesNotKnow_When_OneOfTwoPronounsIsUnclear()
    {
        var target = InLivingRoomAfterExaminingTheLamp(FakeJev.Answering("sword", 0.5, gameThing: 0.95));

        var response = await target.GetResponse("give it to him");

        response.Should().Contain("I don't know what you mean by \"it\".");
        target.Context.PendingClarificationCommand.Should().BeNull();
    }

    [Test]
    public async Task FallsBackToTheGptResolver_When_JevGivesNoAnswer()
    {
        var target = InLivingRoomAfterExaminingTheLamp(new FakeJev((_, _) => null));

        await target.GetResponse("take it");

        _parser.GptCalls.Should().Be(1);
        // ...and then, as before Jev, ItProcessor puts the last noun in.
        target.Context.HasItem<Lantern>().Should().BeTrue();
    }

    [Test]
    public async Task LeavesAPronounRightAfterAMove_ToTheCarriedAntecedent()
    {
        var jev = FakeJev.Answering("sword", 0.95, gameThing: 0.95);
        var target = InLivingRoomAfterExaminingTheLamp(jev);
        target.Context.Take(Repository.GetItem<Lantern>());
        target.Context.LastInput = "north";

        await target.GetResponse("drop it");

        jev.Requests.Should().Be(0);
        target.Context.HasItem<Lantern>().Should().BeFalse();
    }

    [Test]
    public async Task Should_DropBoth_When_ThePlayerTakesTwoThingsThenSaysDropThem()
    {
        // Issue #626, with the answers Jev gave live: told only about the last turn ("take bottle"), its yes/no
        // questions say "them" is the bottle (0.85) and not the sack (0.03). One singular object can't be "them", so
        // the word was left as typed, nothing downstream could resolve it, and nothing was dropped. "them" is the
        // run of takes the game recorded: the sack and the bottle.
        var jev = FakeJev.Answering("bottle", 0.9, gameThing: 0.95,
            sets: new Dictionary<string, double> { ["bottle"] = 0.85, ["sack"] = 0.03 });
        _parser = new RecordingParser();
        var target = GetTarget(_parser, jev);
        target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
        await target.GetResponse("take sack");
        await target.GetResponse("take bottle");

        await target.GetResponse("drop them");

        target.Context.HasItem<BrownSack>().Should().BeFalse();
        target.Context.HasItem<Bottle>().Should().BeFalse();
    }

    /// <summary>Records what reaches the parser, and counts calls to the GPT pronoun resolver (which declines).</summary>
    private sealed class RecordingParser() : TestParser(new ZorkOneGlobalCommandFactory())
    {
        public List<string> Parsed { get; } = [];

        public int GptCalls { get; private set; }

        public override Task<IntentBase> DetermineComplexIntentType(string? input, string locationDescription,
            string sessionId)
        {
            Parsed.Add(input ?? "");
            return base.DetermineComplexIntentType(input, locationDescription, sessionId);
        }

        public override Task<string?> ResolvePronounsAsync(string input, string? lastInput, string? lastResponse)
        {
            GptCalls++;
            return Task.FromResult<string?>(null);
        }
    }
}
