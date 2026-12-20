using GameEngine.Pronouns;
using ZorkAI.Jev;

namespace UnitTests.Pronouns;

/// <summary>
///     The resolver's rules, with Jev's answers made up: what each combination of answers must turn into. The real
///     answers are measured by the pronoun corpus in <c>IntegrationTests/Pronouns</c>.
/// </summary>
public class ScopedPronounResolverTests
{
    private static readonly PronounCandidate Leaflet = new("leaflet", "leaflet", ["leaflet"], "the leaflet", false, false);

    private static readonly PronounCandidate Mailbox =
        new("mailbox", "mailbox", ["mailbox", "small mailbox"], "the mailbox", false, false);

    private static readonly PronounCandidate Candles =
        new("candles", "candles", ["candles", "pair of candles"], "the candles", false, true);

    private static readonly PronounCandidate Troll = new("troll", "troll", ["troll"], "the troll", true, false);

    private static PronounQuery Query(string command, params PronounCandidate[] candidates) =>
        new(command, "look", "West of House", candidates, null);

    private static Task<IReadOnlyList<SlotResolution>?> Resolve(PronounQuery query, string choice, double confidence,
        double gameThing, Dictionary<string, double>? sets = null) =>
        new ScopedPronounResolver(FakeJev.Answering(choice, confidence, gameThing, sets)).ResolveAsync(query);

    [Test]
    public async Task Should_MakeThemTheWholeRun_When_JevPicksOneSingularPartOfIt()
    {
        // Issue #626: took the leaflet, then the mailbox (as a stand-in pair); Jev, seeing the last turn, says the
        // mailbox alone.
        var query = Query("drop them", Leaflet, Mailbox, Troll) with { LastGroup = ["leaflet", "mailbox"] };

        var got = await Resolve(query, "mailbox", 0.9, 0.95, new Dictionary<string, double> { ["mailbox"] = 0.85 });

        got!.Single().Value.Should().Be("leaflet+mailbox");
    }

    [Test]
    public async Task Should_KeepJevsPluralPick_When_ItIsPartOfTheRun()
    {
        // "take candles. take leaflet. light them": the candles alone can be "them", so Jev's pick stands. The run
        // rule is for a single singular pick, which can never be "them" on its own.
        var query = Query("light them", Candles, Leaflet, Troll) with { LastGroup = ["candles", "leaflet"] };

        var got = await Resolve(query, "candles", 0.9, 0.95, new Dictionary<string, double> { ["candles"] = 0.9 });

        got!.Single().Value.Should().Be("candles");
    }

    [Test]
    public async Task Should_KeepJevsSet_When_ItPicksSomethingOutsideTheRun()
    {
        var query = Query("kill them", Leaflet, Mailbox, Troll) with { LastGroup = ["leaflet", "mailbox"] };

        var got = await Resolve(query, "troll", 0.9, 0.95,
            new Dictionary<string, double> { ["mailbox"] = 0.85, ["troll"] = 0.9 });

        got!.Single().Value.Should().Be("mailbox+troll");
    }

    [Test]
    public async Task NamesTheObject_When_TheGateAndTheChoiceAgree()
    {
        var got = await Resolve(Query("read it", Leaflet, Mailbox), "leaflet", 0.95, 0.97);
        got!.Single().Value.Should().Be("leaflet");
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
    public async Task NamesASet_ForThem()
    {
        var got = await Resolve(Query("drop them", Leaflet, Candles), "candles", 0.9, 0.9,
            new Dictionary<string, double> { ["leaflet"] = 0.8, ["candles"] = 0.9 });
        got!.Single().Value.Should().Be("candles+leaflet");
    }

    [Test]
    public async Task LeavesThem_When_TheOnlyObjectIsSingular()
    {
        var got = await Resolve(Query("drop them", Leaflet, Troll), "leaflet", 0.9, 0.9,
            new Dictionary<string, double> { ["leaflet"] = 0.8 });
        got!.Single().Value.Should().Be("LEAVE");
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
