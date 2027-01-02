using ZorkOne.Item;
using ZorkOne.GlobalCommand;
using Moq;
using Model.AIParsing;
using FluentAssertions;
using GameEngine;
using Model.Intent;
using ZorkOne.Location;

namespace ZorkOne.Tests;

/// <summary>
///     Issue #317: the Living Room description calls the inscription above the west door
///     "strange gothic lettering". When a player echoes that wording — e.g. "read gothic lettering"
///     — the AI parser folds the adjective into the noun (Noun = "gothic lettering"), so the bare
///     "lettering" entry in the handler's noun list never matched and the command silently failed.
///     The fix adds the adjective forms to the noun list so the player's most natural action works.
/// </summary>
[TestFixture]
public class LivingRoomTests : EngineTestsBase
{
    private const string Expected = "This space intentionally left blank";

    // Drives the location handler directly with the compound noun the AI parser actually produces,
    // since the unit-test parser would never assemble "gothic lettering" from these words.
    private async Task<string?> ReadLettering(string verb, string noun)
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<LivingRoom>();

        var result = await Repository.GetLocation<LivingRoom>().RespondToSimpleInteraction(
            new SimpleIntent { Verb = verb, Noun = noun, OriginalInput = $"{verb} {noun}" },
            target.Context, Client.Object, null!);

        return result?.InteractionMessage;
    }

    [TestCase("read", "gothic lettering")]
    [TestCase("examine", "gothic lettering")]
    [TestCase("read", "strange gothic lettering")]
    public async Task ReadGothicLettering_Translates(string verb, string noun)
    {
        var message = await ReadLettering(verb, noun);

        message.Should().Contain(Expected);
    }

    // Regression: the bare wording must still work.
    [TestCase("read", "lettering")]
    [TestCase("examine", "engravings")]
    public async Task ReadBareLettering_StillTranslates(string verb, string noun)
    {
        var message = await ReadLettering(verb, noun);

        message.Should().Contain(Expected);
    }

    /// <summary>
    ///     The live parser reads the room description, and with the gold coffin in the case it turns "gold" into "gold
    ///     coffin". The player is holding something called exactly "gold", so that is what they meant.
    /// </summary>
    [TestCase("put gold in case", "gold coffin", true)]
    [TestCase("put gold coffin in case", "gold coffin", false)] // their own words
    public async Task PutGoldInCase_WithTheGoldCoffinAlreadyThere(string input, string parsedNoun, bool placed)
    {
        var aiParser = new Mock<IAIParser>();
        aiParser.Setup(s => s.AskTheAIParser(input, It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(
            new MultiNounIntent
            {
                Verb = "put", NounOne = parsedNoun, Preposition = "in", NounTwo = "case", OriginalInput = input
            });
        var target = GetTarget(new IntentParser(aiParser.Object, new ZorkOneGlobalCommandFactory()));
        target.Context.CurrentLocation = Repository.GetLocation<LivingRoom>();
        var trophyCase = Repository.GetItem<TrophyCase>();
        trophyCase.IsOpen = true;
        trophyCase.ItemPlacedHere(Repository.GetItem<Coffin>());
        target.Context.Take(Repository.GetItem<PotOfGold>());

        await target.GetResponse(input);

        // Whichever they named, the other is where it was: the coffin in the case, and the gold in hand unless
        // it was the gold they put there.
        trophyCase.HasItem<PotOfGold>().Should().Be(placed);
        trophyCase.HasItem<Coffin>().Should().BeTrue();
        target.Context.HasItem<PotOfGold>().Should().Be(!placed);
    }
}
