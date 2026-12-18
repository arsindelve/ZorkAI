using GameEngine;
using GameEngine.Item;
using GameEngine.Item.MultiItemProcessor;
using Model.Intent;
using Model.Item;
using UnitTests.SingleNounProcessors;
using ZorkOne;
using ZorkOne.GlobalCommand;

namespace UnitTests.MultiNounProcessors;

public class PutProcessorTests : EngineTestsBase
{
    [Test]
    public void PutProcessor_WrongItemOneType()
    {
        var target = new PutProcessor();
        Assert.Throws<Exception>(() => target.Process(null!, null!, null!, new MadeUpItem()));
    }

    [Test]
    public void PutProcessor_ReceiverCannotHoldItems()
    {
        var target = new PutProcessor();
        var result = target.Process(null!, null!, new Lantern(), new Sword());
        result.Should().BeNull();
    }

    [Test]
    public void PutProcessor_NoVerbMatch()
    {
        var target = new PutProcessor();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "cut",
            NounOne = "lantern",
            NounTwo = "mailbox",
            Preposition = "with",
            OriginalInput = ""
        }, null!, new Lantern(), new Mailbox());

        // Assert
        result.Should().BeNull();
    }

    [Test]
    public void PutProcessor_NoPrepositionMatch()
    {
        var target = new PutProcessor();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "lantern",
            NounTwo = "mailbox",
            Preposition = "over",
            OriginalInput = ""
        }, null!, new Lantern(), new Mailbox());

        // Assert
        result.Should().BeNull();
    }

    [Test]
    public void PutProcessor_IDontHaveTheThing()
    {
        var target = new PutProcessor();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "lantern",
            NounTwo = "mailbox",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, new Lantern(), new Mailbox());

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("You don't have the lantern");
    }

    [Test]
    public void PutProcessor_TheContainerIsClosed()
    {
        var target = new PutProcessor();
        var lantern = Repository.GetItem<Lantern>();
        lantern.CurrentLocation = new ZorkIContext();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "lantern",
            NounTwo = "mailbox",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, lantern, new Mailbox());

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("closed");
    }

    [Test]
    public void PutProcessor_MailBoxOneItemSuccess()
    {
        var target = new PutProcessor();
        var leaflet = Repository.GetItem<Leaflet>();
        var mailbox = Repository.GetItem<Mailbox>();
        mailbox.RemoveItem(leaflet);
        ((IOpenAndClose)mailbox).IsOpen = true;
        leaflet.CurrentLocation = new ZorkIContext();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "leaflet",
            NounTwo = "mailbox",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, leaflet, mailbox);

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("Done");
        leaflet.CurrentLocation.Should().Be(mailbox);
    }

    [Test]
    public void PutProcessor_MailBoxRope_Success()
    {
        var target = new PutProcessor();
        var leaflet = Repository.GetItem<Leaflet>();

        var rope = Repository.GetItem<Rope>();
        var mailbox = Repository.GetItem<Mailbox>();
        mailbox.RemoveItem(leaflet);
        ((IOpenAndClose)mailbox).IsOpen = true;
        rope.CurrentLocation = new ZorkIContext();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "rope",
            NounTwo = "mailbox",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, rope, mailbox);

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("Done");
        rope.CurrentLocation.Should().Be(mailbox);
    }

    [Test]
    public void PutProcessor_MailBoxLantern_Fail()
    {
        var target = new PutProcessor();
        var leaflet = Repository.GetItem<Leaflet>();

        var lantern = Repository.GetItem<Lantern>();
        var mailbox = Repository.GetItem<Mailbox>();
        mailbox.RemoveItem(leaflet);
        ((IOpenAndClose)mailbox).IsOpen = true;
        lantern.CurrentLocation = new ZorkIContext();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "lantern",
            NounTwo = "mailbox",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, lantern, mailbox);

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("no room");
    }

    [Test]
    public void PutProcessor_CaseCanHoldTwoLargeItems()
    {
        var target = new PutProcessor();
        var sword = Repository.GetItem<Sword>();
        var painting = Repository.GetItem<Painting>();
        var trophyCase = Repository.GetItem<TrophyCase>();
        ((IOpenAndClose)trophyCase).IsOpen = true;
        painting.CurrentLocation = trophyCase;
        sword.CurrentLocation = new ZorkIContext();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "sword",
            NounTwo = "case",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, sword, trophyCase);

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("Done");
        painting.CurrentLocation.Should().Be(trophyCase);
        sword.CurrentLocation.Should().Be(trophyCase);
    }

    [Test]
    public void PutProcessor_MailBoxNoRoomForLargeItem()
    {
        var target = new PutProcessor();
        var sword = Repository.GetItem<Sword>();
        var mailbox = Repository.GetItem<Mailbox>();
        ((IOpenAndClose)mailbox).IsOpen = true;
        sword.CurrentLocation = new ZorkIContext();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "sword",
            NounTwo = "mailbox",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, sword, mailbox);

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("no room");
        sword.CurrentLocation.Should().NotBe(mailbox);
    }

    [Test]
    public void PutProcessor_NothingCanGoInTheBottle()
    {
        var target = new PutProcessor();
        var garlic = Repository.GetItem<Garlic>();
        var bottle = Repository.GetItem<Bottle>();
        ((IOpenAndClose)bottle).IsOpen = true;
        garlic.CurrentLocation = new ZorkIContext();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "garlic",
            NounTwo = "bottle",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, garlic, bottle);

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("no room");
        garlic.CurrentLocation.Should().NotBe(bottle);
    }

    [Test]
    public void PutProcessor_MailboxOnlyHoldTwoSmallItems()
    {
        var target = new PutProcessor();
        var garlic = Repository.GetItem<Garlic>();
        var knife = Repository.GetItem<NastyKnife>();
        var leaflet = Repository.GetItem<Leaflet>();
        var mailbox = Repository.GetItem<Mailbox>();

        mailbox.ItemPlacedHere(leaflet);
        mailbox.ItemPlacedHere(knife);

        ((IOpenAndClose)mailbox).IsOpen = true;
        var context = new ZorkIContext();
        garlic.CurrentLocation = context;
        knife.CurrentLocation = context;
        leaflet.CurrentLocation = mailbox;

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "garlic",
            NounTwo = "mailbox",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, garlic, mailbox);

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("no room");
        garlic.CurrentLocation.Should().NotBe(mailbox);
    }

    /// <summary>
    ///     Issue #417: a typed container's NoRoomMessage is free to assert occupancy ("There's already
    ///     a spool in the reader"), so it must never answer an item the container could not hold at any
    ///     size. HaveRoomForItem is size-based, so checking room first made an EMPTY container blame
    ///     room for what was really a type mismatch. This guards the ordering in the engine itself -
    ///     no Zork container is typed, so only the game suites would otherwise catch a regression here.
    /// </summary>
    [Test]
    public void PutProcessor_WrongTypeAndTooBig_RefusesOnTypeNotRoom()
    {
        var target = new PutProcessor();
        var sword = Repository.GetItem<Sword>(); // Size 5, far bigger than the receiver holds
        var receiver = new OnlyHoldsLeafletsContainer();
        sword.CurrentLocation = new ZorkIContext();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "sword",
            NounTwo = "tiny box",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, sword, receiver);

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("only holds leaflets");
        result.InteractionMessage.Should().NotContain("occupied");
        sword.CurrentLocation.Should().NotBe(receiver);
    }

    /// <summary>
    ///     The companion to the test above: a receiver that IS the right type still gets the room
    ///     refusal, so moving the type check first did not disable the room check.
    /// </summary>
    [Test]
    public void PutProcessor_RightTypeButTooBig_StillRefusesOnRoom()
    {
        var target = new PutProcessor();
        var leaflet = Repository.GetItem<Leaflet>();
        var receiver = new OnlyHoldsLeafletsContainer();
        receiver.ItemPlacedHere(Repository.GetItem<Matchbook>()); // fills the single slot
        leaflet.CurrentLocation = new ZorkIContext();

        // Act
        var result = target.Process(new MultiNounIntent
        {
            Verb = "put",
            NounOne = "leaflet",
            NounTwo = "tiny box",
            Preposition = "inside",
            OriginalInput = ""
        }, null!, leaflet, receiver);

        // Assert
        result.Should().NotBeNull();
        result!.InteractionHappened.Should().BeTrue();
        result.InteractionMessage.Should().Contain("occupied");
        leaflet.CurrentLocation.Should().NotBe(receiver);
    }

    [TestCase("drop the sword in the trophy case")]
    [TestCase("drop the sword into the trophy case")]
    public async Task DropItemInContainer_PutsItThere(string input)
    {
        // PR #449 review: DROP X IN Y is PUT X IN Y in the original (zork1/gsyntax.zil:183,
        // DROP OBJECT IN OBJECT = V-PUT). The production deterministic parser now hands this over as a
        // two-noun command with the verb the player typed, so the put handler has to accept "drop" too -
        // before, nothing took it and the sword stayed in the player's hands.
        var target = GetTarget(new DeterministicFirstTestParser(new ZorkOneGlobalCommandFactory()));
        target.Context.CurrentLocation = Repository.GetLocation<LivingRoom>();
        var sword = Repository.GetItem<Sword>();
        target.Context.Take(sword);
        var trophyCase = Repository.GetItem<TrophyCase>();
        trophyCase.IsOpen = true;

        await target.GetResponse(input);

        trophyCase.Items.Should().Contain(sword);
        target.Context.HasItem<Sword>().Should().BeFalse();
    }

    /// <summary>
    ///     A type-restricted container with room for exactly one item, whose NoRoomMessage asserts
    ///     occupancy the way SpoolReader's does - so a type mismatch answered with it would be a lie.
    /// </summary>
    private class OnlyHoldsLeafletsContainer : ContainerBase
    {
        public override string[] NounsForMatching => ["tiny box"];

        protected override int SpaceForItems => 1;

        public override Type[] CanOnlyHoldTheseTypes => [typeof(Leaflet)];

        public override string CanOnlyHoldTheseTypesErrorMessage(string nameOfItemWeTriedToPlace) =>
            "That box only holds leaflets. ";

        public override string NoRoomMessage => "The box is already occupied. ";

        public override void Init()
        {
        }
    }
}