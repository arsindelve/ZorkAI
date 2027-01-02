using GameEngine.Pronouns;
using ZorkAI.Jev;

namespace UnitTests.Pronouns;

/// <summary>
///     The resolver's rules, with Jev's answers made up: what each combination of answers must turn into. The real
///     answers are measured by the pronoun corpus in <c>IntegrationTests/Pronouns</c>.
/// </summary>
public class ScopedPronounResolverTests
{
    private static readonly PronounCandidate Leaflet = new("leaflet", "leaflet", ["leaflet"], "the leaflet", false);

    private static readonly PronounCandidate Mailbox =
        new("mailbox", "mailbox", ["mailbox", "small mailbox"], "the mailbox", false);

    private static readonly PronounCandidate Troll = new("troll", "troll", ["troll"], "the troll", true);

    private static PronounQuery Query(string command, params PronounCandidate[] candidates) =>
        new(command, "look", "West of House", candidates, null);

    private static Task<IReadOnlyList<SlotResolution>?> Resolve(PronounQuery query, string choice, double confidence,
        double gameThing) =>
        new ScopedPronounResolver(FakeJev.Answering(choice, confidence, gameThing)).ResolveAsync(query);

    [Test]
    public async Task NamesTheObject_When_TheGateAndTheChoiceAgree()
    {
        var got = await Resolve(Query("read it", Leaflet, Mailbox), "leaflet", 0.95, 0.97);
        got!.Single().Value.Should().Be("leaflet");
    }

    private static readonly PronounCandidate Sack = new("sack", "brown sack", ["brown sack", "sack"], "brown sack", false);
    private static readonly PronounCandidate Lunch = new("lunch", "lunch", ["lunch"], "lunch, in the brown sack", false);
    private static readonly PronounCandidate Garlic = new("garlic", "clove of garlic", ["garlic"], "garlic, in the brown sack", false);

    /// <summary>What Jev is asked about the word, with its answers made up.</summary>
    private static async Task<string> ChoiceQuestion(PronounQuery query)
    {
        var asked = "";
        var jev = new FakeJev((_, q) =>
        {
            var options = (IReadOnlyDictionary<string, string>)q.Criteria;
            if (options.ContainsKey("game_thing"))
                return new JevAnswer("choice", null, "game_thing", 0.99, null, "{}");

            asked = q.Instructions;
            return new JevAnswer("choice", null, "unclear", 0.5, null, "{}");
        });
        await new ScopedPronounResolver(jev).ResolveAsync(query);
        return asked;
    }

    private static PronounQuery AfterOpeningTheSack(string command, params string[] shown) =>
        new(command, "open sack", "Opening the brown sack reveals a lunch, and a clove of garlic.",
            [Sack, Lunch, Garlic], "sack", shown);

    [Test]
    public async Task TellsJevThatItIsNotOneOfSeveralThingsShown_When_TheReplyShowedSeveral()
    {
        // "open sack", "take it": Jev could not tell the sack from the two things the reply showed in it, and the
        // game asked. "it" is the thing the command acted on unless the new command only fits what was shown.
        var asked = await ChoiceQuestion(AfterOpeningTheSack("take it", "lunch", "garlic"));

        asked.Should().Contain("has just shown 2 things in the brown sack: the lunch and the clove of garlic")
            .And.Contain("'it' is the brown sack");
    }

    [Test]
    public async Task SaysNothingOfThingsShown_When_TheReplyShowedOne()
    {
        // "open mailbox", "take it" is the leaflet: one thing shown is what "it" most often means.
        var asked = await ChoiceQuestion(AfterOpeningTheSack("take it", "lunch"));

        asked.Should().NotContain("has just shown");
    }

    [Test]
    public async Task SaysNothingOfThingsShown_When_TheWordIsNotIt()
    {
        var asked = await ChoiceQuestion(AfterOpeningTheSack("take that", "lunch", "garlic"));

        asked.Should().NotContain("has just shown");
    }

    [Test]
    public async Task LeavesTheWord_When_TheGateSaysItIsNotAThing()
    {
        var got = await Resolve(Query("ha, I knew it", Leaflet, Mailbox), "leaflet", 0.95, 0.05);
        got!.Single().Value.Should().Be("LEAVE");
    }

    [Test]
    public async Task LeavesTheWord_When_JevSaysItIsNotAReference()
    {
        var got = await Resolve(Query("what time is it", Leaflet, Mailbox), "not_a_reference", 0.9, 0.9);
        got!.Single().Value.Should().Be("LEAVE");
    }

    [Test]
    public async Task Asks_When_JevLeansToAnObjectButIsUnsure()
    {
        var got = await Resolve(Query("close it", Leaflet, Mailbox), "leaflet", 0.55, 0.9);
        got!.Single().Value.Should().Be("ASK");
    }

    [Test]
    public async Task LeavesTheWord_When_JevSaysUnclear()
    {
        var got = await Resolve(Query("take it", Leaflet, Mailbox), "unclear", 0.9, 0.9);
        got!.Single().Why.Should().EndWith("not worth asking");
    }

    [Test]
    public async Task LeavesTheWord_When_UnsureAndTheWordIsADemonstrative()
    {
        var got = await Resolve(Query("take that", Leaflet, Mailbox), "leaflet", 0.55, 0.9);
        got!.Single().Value.Should().Be("LEAVE");
    }

    [Test]
    public async Task LeavesTheWord_When_ADemonstrativeIsFollowedByANoun()
    {
        var got = await Resolve(Query("open that small mailbox", Leaflet, Mailbox), "mailbox", 0.99, 0.99);
        got!.Single().Why.Should().StartWith("rule: determiner");
    }

    [TestCase("light it")]
    [TestCase("please light it")]
    [TestCase("light the candles with it")]
    public async Task Should_StillOfferAnObject_When_OneOfItsNamesIsTheVerb(string command)
    {
        // "light" is one of the lantern's nouns. As the verb it names nothing, so it must not take the lantern out
        // of what "it" can mean: that left "take lantern", "light it" with nothing to refer to.
        var lantern = new PronounCandidate("lantern", "lantern", ["lantern", "lamp", "light"], "the lantern", false);

        var got = await Resolve(Query(command, lantern, Mailbox), "lantern", 0.95, 0.97);

        got!.Single().Value.Should().Be("lantern");
    }

    [Test]
    public async Task Should_NotOfferAnObject_When_TheClauseNamesItAsAThing()
    {
        var lantern = new PronounCandidate("lantern", "lantern", ["lantern", "lamp", "light"], "the lantern", false);

        var got = await Resolve(Query("shake the light until it rattles", lantern), "lantern", 0.95, 0.97);

        got!.Single().Why.Should().Be("rule: nothing in scope to refer to");
    }

    [Test]
    public async Task Should_NotOfferAnObject_When_ThatFollowsItsName()
    {
        // "that" opens a clause about the troll; it is not a second mention to work out.
        var got = await Resolve(Query("kill the troll that is blocking the way", Troll), "troll", 0.95, 0.97);

        got!.Single().Why.Should().Be("rule: nothing in scope to refer to");
    }

    [Test]
    public async Task OffersOnlyCreatures_ForHimAndHer()
    {
        var got = await Resolve(Query("give it to him", Leaflet, Mailbox), "leaflet", 0.95, 0.95);
        got!.Select(r => r.Value).Should().Equal("leaflet", "LEAVE");
        got![1].Why.Should().Be("rule: nothing in scope to refer to");
    }

    [Test]
    public async Task NamesACreature_ForHim()
    {
        var got = await Resolve(Query("attack him", Leaflet, Troll), "troll", 0.95, 0.95);
        got!.Single().Value.Should().Be("troll");
    }

    [Test]
    public async Task AnswersNothing_When_ThereIsNoPronoun()
    {
        var jev = FakeJev.Answering("leaflet", 0.9, 0.9);
        var got = await new ScopedPronounResolver(jev).ResolveAsync(Query("read leaflet", Leaflet));
        got.Should().BeEmpty();
        jev.Requests.Should().Be(0);
    }

    [Test]
    public async Task DoesNotAskJev_When_RulesSettleEveryWord()
    {
        var jev = FakeJev.Answering("leaflet", 0.9, 0.9);
        // "him" has no creature to stand for; "it" can't be the leaflet its own clause names.
        var got = await new ScopedPronounResolver(jev).ResolveAsync(Query("give him the leaflet and put the leaflet in it",
            Leaflet));
        got!.Select(r => r.Value).Should().Equal("LEAVE", "LEAVE");
        jev.Requests.Should().Be(0);
    }

    [Test]
    public async Task ReturnsNull_When_JevGivesNoAnswer()
    {
        var got = await new ScopedPronounResolver(new FakeJev((_, _) => null)).ResolveAsync(Query("read it", Leaflet));
        got.Should().BeNull();
    }

    [Test]
    public async Task ReturnsNull_When_OnlyTheGateIsMissing()
    {
        // Deciding on the choice alone would undo the gate: "I knew it" would become "I knew leaflet".
        var choiceOnly = new FakeJev((_, q) => ((IReadOnlyDictionary<string, string>)q.Criteria).ContainsKey("game_thing")
            ? null
            : new JevAnswer("choice", null, "leaflet", 0.99, null, "{}"));
        var got = await new ScopedPronounResolver(choiceOnly).ResolveAsync(Query("I knew it", Leaflet));
        got.Should().BeNull();
    }

    [Test]
    public async Task UsesTheModelItWasTunedOn()
    {
        var jev = FakeJev.Answering("leaflet", 0.9, 0.9);
        await new ScopedPronounResolver(jev).ResolveAsync(Query("read it", Leaflet));
        jev.Models.Should().OnlyContain(m => m == ScopedPronounResolver.Model);
    }
}
