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
    public void MarksCreaturesAndPluralThings()
    {
        var target = GetLitTargetAt<TrollRoom>();
        target.Context.Take(Repository.GetItem<Candles>());

        var candidates = PronounScope.Build("give them to him", target.Context).Candidates;

        candidates.Single(c => c.Id == "troll").Animate.Should().BeTrue();
        candidates.Single(c => c.Id == "troll").Description.Should().Contain("a creature");
        candidates.Single(c => c.Id == "candles").Plural.Should().BeTrue();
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
        // The ID card is remembered by its first noun, "card", which the kitchen access card (held first) also
        // answers to. Both "it" and the run of takes must mean the ID card, not whichever card comes first.
        var target = GetLitTargetAt<Kitchen>();
        target.Context.ItemPlacedHere(Repository.GetItem<Planetfall.Item.Kalamontee.Admin.KitchenAccessCard>());
        var idCard = Repository.GetItem<Planetfall.Item.Feinstein.IdCard>();
        target.Context.ItemPlacedHere(idCard);
        target.Context.RememberAntecedentNoun("sack", "take");
        target.Context.RememberAntecedentNoun(idCard.NounsForMatching[0], "take");

        var query = PronounScope.Build("drop them", target.Context);

        var idCardId = query.Candidates.Single(c => c.Name == "card").Id;
        query.LastActedOn.Should().Be(idCardId);
        query.JustTaken.Should().Contain(idCardId).And.HaveCount(2);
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
