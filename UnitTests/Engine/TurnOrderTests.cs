using GameEngine;
using GameEngine.Item;
using Model.AIGeneration;
using Model.Interface;
using Model.Item;
using Model.Location;
using ZorkOne;
using ZorkOne.GlobalCommand;

namespace UnitTests.Engine;

/// <summary>
///     The order a turn's steps run in. Each test here holds one ordering rule that the engine used to carry only
///     in comments; the rules that already had a test are listed at the bottom so they are not written twice.
/// </summary>
public class TurnOrderTests : EngineTestsBase
{
    private sealed class Bob : ItemBase, ICanBeTalkedTo
    {
        public string? Heard { get; private set; }

        public override string[] NounsForMatching => ["bob"];

        public override string GenericDescription(ILocation? currentLocation) => string.Empty;

        public Task<string> OnBeingTalkedTo(string text, IContext context, IGenerationClient client)
        {
            Heard = text;
            return Task.FromResult("Bob nods.");
        }
    }

    /// <summary>A parser whose GPT pronoun resolver rewrites every command to the same thing.</summary>
    private sealed class RewritingParser(string rewrittenTo) : TestParser(new ZorkOneGlobalCommandFactory())
    {
        public override Task<string?> ResolvePronounsAsync(string input, string? lastInput, string? lastResponse) =>
            Task.FromResult<string?>(rewrittenTo);
    }

    [Test]
    public async Task APendingQuestion_GetsTheNextInput_BeforeItIsReadAsACommand()
    {
        var target = GetTargetWithRealParser();
        target.Runtime = Runtime.Console;

        var question = await target.GetResponse("quit");
        var answer = await target.GetResponse("look");

        question.Should().Contain("Do you wish to leave the game?");
        answer.Should().NotContain("West Of House");
    }

    [Test]
    public async Task ASentenceThatAsksAQuestion_StopsTheSentencesAfterIt()
    {
        var target = GetTargetWithRealParser();
        target.Runtime = Runtime.Console;

        var response = await target.GetResponse("quit. north");

        response.Should().Contain("Do you wish to leave the game?");
        target.Context.CurrentLocation.Should().BeOfType<WestOfHouse>();
    }

    [Test]
    public async Task TheRoom_SeesTheWordsThePlayerTyped_NotThePronounRewrite()
    {
        // The Loud Room echoes the last word typed. The pronoun resolver's rewrite is for the parser.
        var target = GetTarget(new RewritingParser("say platinum bar"));
        target.Context.CurrentLocation = Repository.GetLocation<LoudRoom>();
        target.Context.LastInput = "examine bar";

        var response = await target.GetResponse("say it");

        response.Should().Contain("it it ...");
    }

    [Test]
    public async Task Them_SaidToACharacter_ReachesTheCharacter_InsteadOfBeingRefused()
    {
        var target = GetTarget();
        var bob = Repository.GetItem<Bob>();
        ((ICanContainItems)target.Context.CurrentLocation).ItemPlacedHere(bob);

        var response = await target.GetResponse("bob, tell me about them");

        response.Should().Contain("Bob nods.");
        response.Should().NotContain("You'll have to specify");
        bob.Heard.Should().NotBeNull();
    }

    [Test]
    public async Task ASystemCommand_IsNotRepeatedByAgain()
    {
        // System commands return before the "again" step records anything, so "g" repeats the last real command.
        var target = GetTargetWithRealParser();

        await target.GetResponse("north");
        await target.GetResponse("verbose");
        await target.GetResponse("g");

        target.Context.CurrentLocation.Should().NotBeOfType<NorthOfHouse>();
    }

    // Already held elsewhere:
    //  - a system command beats a room that answers everything: EchoAndMagicWordTests.LoudRoom_CanStillQuit
    //  - a room that answers everything beats a free command: EchoAndMagicWordTests.LoudRoom_EchoingAFreeCommandWord_StillCountsAsATurn
    //  - system commands work for a dead player: SpiritDeathTests.PermanentlyDead_SystemCommandsStillWork
    //  - a free command skips the survival clock, also when repeated with "g": Planetfall FreeMetaCommandTests
    //  - "them" in a command is refused: PronounEngineTests.Should_AskThePlayerToSpecify_When_TheySayThem
    //  - "look at" is "examine", and "look in inventory" is not: NormalizeLookAtTests, ExamineVerbsTests
    //  - a reply to "which one?" that is a new command runs as one: DisambiguationTests
}
