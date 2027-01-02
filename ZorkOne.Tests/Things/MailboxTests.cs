using ZorkOne.Item;
using ZorkOne.GlobalCommand;
using Moq;
using Model.AIParsing;
using Model;
using FluentAssertions;
using GameEngine;
using ZorkOne.Location;

namespace ZorkOne.Tests.Things;

public class MailboxTests : EngineTestsBase
{
    [Test]
    public async Task Should_ListContents_When_ExaminingOpenMailbox()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<WestOfHouse>();

        await target.GetResponse("open mailbox");
        var response = await target.GetResponse("examine mailbox");

        response.Should().Contain("leaflet");
        response.Should().NotBe("It's open. ");
    }

    [Test]
    public async Task Should_ListContents_When_LookingInOpenMailbox()
    {
        // Issue #396: "look in <container>" is the canonical Infocom phrasing for inspecting an open
        // container's contents (ZIL: LOOK IN OBJECT -> V-LOOK-INSIDE). It must list the contents, not
        // be mis-parsed as an "in" movement ("You cannot go that way.") or collapse to the room LOOK.
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<WestOfHouse>();

        await target.GetResponse("open mailbox");
        var response = await target.GetResponse("look in mailbox");

        response.Should().Contain("leaflet");
        response.Should().NotContain("cannot go that way");
    }

    [Test]
    public async Task Should_SayEmpty_When_ExaminingOpenEmptyMailbox()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<WestOfHouse>();

        await target.GetResponse("open mailbox");
        await target.GetResponse("take leaflet");
        var response = await target.GetResponse("examine mailbox");

        response.Should().Contain("open");
        response.Should().Contain("empty");
        response.Should().NotContain("leaflet");
    }

    private GameEngine<ZorkI, ZorkIContext> ParsedAs(string aiResponse)
    {
        var ai = new Mock<IAIParser>();
        ai.Setup(p => p.AskTheAIParser(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((string input, string _, string _) => ParsingHelper.GetIntent(input, aiResponse, null));
        return GetTarget(new IntentParser(ai.Object, new ZorkOneGlobalCommandFactory()));
    }

    // PUT, STUFF, INSERT and PLACE are one verb, and IN, INSIDE and INTO one preposition (zork1/gsyntax.zil:392,
    // 21). Putting something in a container knew "put" and "place", and not "insert" or "stuff".
    [TestCase("put", "in")]
    [TestCase("insert", "into")]
    [TestCase("stuff", "inside")]
    [TestCase("place", "into")]
    public async Task TheLeaflet_GoesInTheMailbox_ByAnyWordTheGameTreatsAsPut(string verb, string preposition)
    {
        var target = ParsedAs(
            $"<intent>act</intent><verb>{verb}</verb><noun>leaflet</noun><noun>mailbox</noun><preposition>{preposition}</preposition>");
        var mailbox = Repository.GetItem<Mailbox>();
        mailbox.IsOpen = true;
        target.Context.Take(Repository.GetItem<Leaflet>());

        var response = await target.GetResponse($"{verb} the leaflet {preposition} the mailbox");

        mailbox.Items.Should().Contain(Repository.GetItem<Leaflet>(), response);
    }
}
