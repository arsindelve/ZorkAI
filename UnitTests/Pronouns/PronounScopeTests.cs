using GameEngine;
using GameEngine.Pronouns;
using Model.Item;

namespace UnitTests.Pronouns;

/// <summary>What the pronoun resolver is told about the live game.</summary>
public class PronounScopeTests : EngineTestsBase
{
    [Test]
    public void OffersWhatIsInTheRoom_ButNotInsideAClosedContainer()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<WestOfHouse>();

        var ids = PronounScope.Build("open it", target.Context).Candidates.Select(c => c.Id).ToList();

        ids.Should().Contain("mailbox").And.NotContain("leaflet");
    }

    [Test]
    public void OffersWhatIsInAnOpenContainer_AndSaysWhere()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<WestOfHouse>();
        ((IOpenAndClose)Repository.GetItem<Mailbox>()).IsOpen = true;

        var leaflet = PronounScope.Build("read it", target.Context).Candidates.Single(c => c.Id == "leaflet");

        leaflet.Description.Should().EndWith(", in the mailbox");
        leaflet.Nouns.Should().Contain("booklet");
    }

    [Test]
    public void SaysWhichThingsTheLastReplyShowedInsideWhatWasActedOn()
    {
        // "open sack", "take it": the reply named two things in the sack, and the resolver has to know that.
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
        ((IOpenAndClose)Repository.GetItem<BrownSack>()).IsOpen = true;
        target.Context.LastInput = "open sack";
        target.Context.LastNoun = "sack";
        target.Context.LastResponse = "Opening the brown sack reveals a lunch, and a clove of garlic. ";

        var query = PronounScope.Build("take it", target.Context);

        query.ShownInside.Should().BeEquivalentTo("lunch", "garlic");
    }

    [Test]
    public void SaysNothingWasShown_When_TheReplyNamesNothingInsideWhatWasActedOn()
    {
        // The sack is open and full, but "examine sack" was answered without naming what is in it.
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<Kitchen>();
        ((IOpenAndClose)Repository.GetItem<BrownSack>()).IsOpen = true;
        target.Context.LastInput = "smell sack";
        target.Context.LastNoun = "sack";
        target.Context.LastResponse = "It smells of hot peppers. ";

        PronounScope.Build("take it", target.Context).ShownInside.Should().BeEmpty();
    }

    [Test]
    public void SaysWhatThePlayerIsCarrying()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<LivingRoom>();
        target.Context.Take(Repository.GetItem<Sword>());

        var sword = PronounScope.Build("drop it", target.Context).Candidates.Single(c => c.Id == "sword");

        sword.Description.Should().EndWith(", which you are carrying");
    }

    [Test]
    public void OffersOnlyWhatThePlayerCarries_InTheDark()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<TrollRoom>();
        target.Context.Take(Repository.GetItem<Leaflet>());

        var ids = PronounScope.Build("attack it", target.Context).Candidates.Select(c => c.Id).ToList();

        ids.Should().Equal("leaflet");
    }

    [Test]
    public void MarksCreatures()
    {
        var target = GetLitTargetAt<TrollRoom>();
        target.Context.Take(Repository.GetItem<Candles>());

        var candidates = PronounScope.Build("give them to him", target.Context).Candidates;

        candidates.Single(c => c.Id == "troll").Animate.Should().BeTrue();
        candidates.Single(c => c.Id == "troll").Description.Should().Contain("a creature");
        candidates.Single(c => c.Id == "lantern").Animate.Should().BeFalse();
    }

    [Test]
    public void OffersTheRoomsScenery()
    {
        var target = GetLitTargetAt<AragainFalls>();

        var waterfall = PronounScope.Build("climb it", target.Context).Candidates
            .SingleOrDefault(c => c.Nouns.Contains("waterfall"));

        waterfall.Should().NotBeNull();
        waterfall!.Noun.Should().Be("waterfall");
    }

    [Test]
    public void KnowsTheLastThingActedOn_AndThePreviousTurn()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<LivingRoom>();
        target.Context.LastNoun = "lamp";
        target.Context.LastInput = "examine lamp";
        target.Context.LastResponse = "The lamp is turned off. ";

        var query = PronounScope.Build("take it", target.Context);

        query.LastActedOn.Should().Be("lantern");
        query.PreviousCommand.Should().Be("examine lamp");
        query.PreviousResponse.Should().Be("The lamp is turned off. ");
    }

    [Test]
    public void Should_FindTheObjectWhoseOwnNameWasRemembered_When_AnotherObjectSharesTheNoun()
    {
        // A game saved before objects were remembered by a noun of their own has the ID card as "card", its first
        // noun, which the kitchen access card (held first) also answers to. "It" must still mean the ID card, not
        // whichever card comes first.
        var target = GetLitTargetAt<Kitchen>();
        target.Context.ItemPlacedHere(Repository.GetItem<Planetfall.Item.Kalamontee.Admin.KitchenAccessCard>());
        var idCard = Repository.GetItem<Planetfall.Item.Feinstein.IdCard>();
        target.Context.ItemPlacedHere(idCard);
        target.Context.LastNoun = idCard.NounsForMatching[0];

        var query = PronounScope.Build("drop it", target.Context);

        var idCardId = query.Candidates.Single(c => c.Item == idCard).Id;
        query.LastActedOn.Should().Be(idCardId);
    }

    [Test]
    public void Should_KnowWhichOneWasHandledLast_When_TwoObjectsShareAName()
    {
        // Both batteries answer to "battery". Remembered by that noun, the last one taken was reported as whichever
        // battery came first, and "drop it" was asked about the wrong one.
        var target = GetLitTargetAt<Kitchen>();
        var old = Repository.GetItem<Planetfall.Item.Kalamontee.Mech.OldBattery>();
        var fresh = Repository.GetItem<Planetfall.Item.Lawanda.Lab.FreshBattery>();
        ((Model.Interface.ICanContainItems)target.Context.CurrentLocation).ItemPlacedHere(old);
        ((Model.Interface.ICanContainItems)target.Context.CurrentLocation).ItemPlacedHere(fresh);

        GameEngine.Item.ItemProcessor.TakeOrDropInteractionProcessor.TakeIt(target.Context, old);
        GameEngine.Item.ItemProcessor.TakeOrDropInteractionProcessor.TakeIt(target.Context, fresh);
        var afterFresh = PronounScope.Build("drop it", target.Context);
        GameEngine.Item.ItemProcessor.TakeOrDropInteractionProcessor.DropIt(target.Context, old);
        var afterOld = PronounScope.Build("take it", target.Context);

        afterFresh.Candidates.Single(c => c.Id == afterFresh.LastActedOn).Item.Should().BeSameAs(fresh);
        afterOld.Candidates.Single(c => c.Id == afterOld.LastActedOn).Item.Should().BeSameAs(old);
    }

    [Test]
    public void Should_ReplaceAPronounWithANounOnlyThatObjectAnswersTo_When_TwoObjectsShareAName()
    {
        var target = GetLitTargetAt<Kitchen>();
        var old = Repository.GetItem<Planetfall.Item.Kalamontee.Mech.OldBattery>();
        var fresh = Repository.GetItem<Planetfall.Item.Lawanda.Lab.FreshBattery>();
        target.Context.ItemPlacedHere(old);
        target.Context.ItemPlacedHere(fresh);

        var query = PronounScope.Build("examine it", target.Context);

        query.Candidates.Single(c => c.Item == old).Noun.Should().Be("old battery");
        query.Candidates.Single(c => c.Item == fresh).Noun.Should().Be("fresh battery");
    }

    [Test]
    public void OffersTheLastNoun_When_NoItemAnswersToIt()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<WestOfHouse>();
        target.Context.LastNoun = "house";

        var query = PronounScope.Build("enter it", target.Context);

        var house = query.Candidates.Single(c => c.Id == "house");
        house.Noun.Should().Be("house");
        query.LastActedOn.Should().Be("house");
    }

    [Test]
    public void DoesNotRepeatTheLastNoun_When_AnItemAnswersToIt()
    {
        var target = GetTarget();
        target.Context.CurrentLocation = Repository.GetLocation<WestOfHouse>();
        target.Context.LastNoun = "mailbox";

        PronounScope.Build("open it", target.Context).Candidates.Count(c => c.Nouns.Contains("mailbox")).Should().Be(1);
    }

    [Test]
    public void GivesEveryCandidateAUniqueId()
    {
        var target = GetLitTargetAt<LivingRoom>();
        target.Context.Take(Repository.GetItem<Sword>());

        var ids = PronounScope.Build("take it", target.Context).Candidates.Select(c => c.Id).ToList();

        ids.Should().OnlyHaveUniqueItems().And.NotContain(id => id.Length == 0);
    }
}
