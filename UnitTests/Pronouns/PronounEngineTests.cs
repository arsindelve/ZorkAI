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

        response.Should().Contain("You'll have to specify what you mean by \"it\".");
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

    /// <summary>The game does not work out what "them" means. It says so and does nothing.</summary>
    [TestCase("drop them")]
    [TestCase("put them down")]
    [TestCase("drop all of them")]
    [TestCase("Drop them but not the sword")]
    [TestCase("put them in the trophy case")]
    public async Task Should_AskThePlayerToSpecify_When_TheySayThem(string command)
    {
        foreach (var jev in new[] { FakeJev.Answering("sword", 0.95, gameThing: 0.95), new FakeJev((_, _) => null) })
        {
            var target = InLivingRoomAfterExaminingTheLamp(jev);
            target.Context.Take(Repository.GetItem<Lantern>());
            target.Context.Take(Repository.GetItem<Sword>());

            var response = await target.GetResponse(command);

            response.Should().Contain("You'll have to specify what you mean by \"them\".");
            target.Context.Items.Select(i => i.GetType()).Should().BeEquivalentTo([typeof(Lantern), typeof(Sword)]);
            target.Context.PendingClarificationCommand.Should().BeNull();
            jev.Requests.Should().Be(0);
            _parser.GptCalls.Should().Be(0);
        }
    }

    /// <summary>"Those" and "these" on their own are "them" by another name.</summary>
    [TestCase("drop those", "those")]
    [TestCase("put these down", "these")]
    public async Task Should_AskThePlayerToSpecify_When_JevSaysTheyMeanThings(string command, string word)
    {
        var target = InLivingRoomAfterExaminingTheLamp(FakeJev.Answering("sword", 0.95, gameThing: 0.95));
        target.Context.Take(Repository.GetItem<Lantern>());
        target.Context.Take(Repository.GetItem<Sword>());

        var response = await target.GetResponse(command);

        response.Should().Contain($"You'll have to specify what you mean by \"{word}\".");
        target.Context.Items.Should().HaveCount(2);
    }

    [Test]
    public async Task Should_CarryOn_When_ThoseOnlyPointsAtTheNextWord()
    {
        var target = InLivingRoomAfterExaminingTheLamp(
            FakeJev.Answering("not_a_reference", 0.95, gameThing: 0.95));

        (await target.GetResponse("take those swords")).Should().NotContain("You'll have to specify");
        _parser.Parsed.Should().Contain("take those swords");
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
