using ZorkAI.Jev;

namespace IntegrationTests.Pronouns;

/// <summary>
///     Keeps the corpus files sound: every case loads, every pronoun is where the slot finder puts it, and every
///     answer names something the resolver could actually give. No network, so these run in CI on every build, and a
///     hand edit to a corpus file that breaks it fails here rather than in a long Jev run.
/// </summary>
[TestFixture]
public class PronounCorpusIntegrityTests
{
    private static IEnumerable<PronounCase> All => PronounCorpus.All;

    [Test]
    public void BothFilesLoad()
    {
        PronounCorpus.Real.Should().NotBeEmpty();
        PronounCorpus.Synthetic.Should().NotBeEmpty();
        PronounCorpus.Real.Should().OnlyContain(c => c.Source == "real" && c.Id.StartsWith("real-"));
        PronounCorpus.Synthetic.Should().OnlyContain(c => c.Source == "synthetic" && c.Id.StartsWith("syn-"));
    }

    [Test]
    public void CaseIdsAreUnique()
    {
        All.GroupBy(c => c.Id).Where(g => g.Count() > 1).Select(g => g.Key).Should().BeEmpty();
    }

    [Test]
    public void EveryCaseHasACommandACategoryAndAPronoun()
    {
        All.Where(c => string.IsNullOrWhiteSpace(c.Command) || c.Categories.Count == 0 || c.Slots.Count == 0)
            .Select(c => c.Id).Should().BeEmpty();
    }

    [Test]
    public void EverySlotIsWherePronounSlotsFindsIt()
    {
        var wrong = All
            .Where(c => !PronounSlots.Find(c.Command).Select(s => (s.Index, s.Word, s.Start))
                .SequenceEqual(c.Slots.Select(s => (s.Index, s.Word, s.Start))))
            .Select(c => $"{c.Id}: '{c.Command}'");

        wrong.Should().BeEmpty("a slot's index, word and start must match PronounSlots.Find on the command");
    }

    [Test]
    public void EveryAnswerIsLeaveAnyOrCandidates()
    {
        var wrong = new List<string>();
        foreach (var c in All)
        {
            var ids = c.Candidates.Select(o => o.Id).ToHashSet();
            foreach (var s in c.Slots)
            {
                if (s.Accept.Count == 0)
                    wrong.Add($"{c.Id}.{s.Index}: no answer");
                if (s.Accept.Contains(PronounSlot.Any) && s.Accept.Count > 1)
                    wrong.Add($"{c.Id}.{s.Index}: '*' with other answers");
                foreach (var a in s.Accept.Where(a => a is not (PronounSlot.Leave or PronounSlot.Any)))
                {
                    var parts = a.Split('+');
                    if (parts.Any(p => !ids.Contains(p)))
                        wrong.Add($"{c.Id}.{s.Index}: '{a}' is not among the candidates");
                    if (!parts.SequenceEqual(parts.Distinct().Order(StringComparer.Ordinal)))
                        wrong.Add($"{c.Id}.{s.Index}: set '{a}' is not sorted or repeats an id");
                }
            }
        }

        wrong.Should().BeEmpty();
    }

    [Test]
    public void CandidatesAreWellFormed()
    {
        var wrong = new List<string>();
        foreach (var c in All)
        {
            if (c.Candidates.GroupBy(o => o.Id).Any(g => g.Count() > 1))
                wrong.Add($"{c.Id}: a candidate id repeats");
            foreach (var o in c.Candidates)
            {
                if (o.Id is "not_a_reference" or "unclear" or "" || o.Id.Contains('+'))
                    wrong.Add($"{c.Id}: candidate id '{o.Id}' is reserved or empty");
                if (o.Nouns.Count == 0 || o.Nouns.Any(n => n != n.ToLowerInvariant() || n.Trim().Length == 0))
                    wrong.Add($"{c.Id}: {o.Id} needs lower-case nouns");
                if (string.IsNullOrWhiteSpace(o.Description))
                    wrong.Add($"{c.Id}: {o.Id} has no description");
            }

            if (c.LastActedOn is not null && c.Candidates.All(o => o.Id != c.LastActedOn))
                wrong.Add($"{c.Id}: lastActedOn '{c.LastActedOn}' is not a candidate");
        }

        wrong.Should().BeEmpty();
    }

    [Test]
    public void RealCasesAreLenientAndSayWhoLabelledThem()
    {
        string[] sources = ["two blind annotators", "adjudicated", "all systems agreed (not hand-checked)"];
        PronounCorpus.Real.SelectMany(c => c.Slots.Select(s => (c.Id, s)))
            .Where(x => x.s.Strict || !sources.Contains(x.s.LabelSource))
            .Select(x => $"{x.Id}.{x.s.Index}")
            .Should().BeEmpty("real answers come from people, so a real case only fails on a harmful answer");
        PronounCorpus.Synthetic.SelectMany(c => c.Slots.Select(s => (c.Id, s)))
            .Where(x => x.s.LabelSource != "constructed")
            .Select(x => $"{x.Id}.{x.s.Index}")
            .Should().BeEmpty();
    }

    [Test]
    public void KnownFailuresNameSlotsThatExist()
    {
        var slots = All.SelectMany(c => c.Slots.Select(s => (c.Id, s.Index))).ToHashSet();
        foreach (var file in Directory.GetFiles(PronounCorpus.Directory, "known-failures.*.tsv"))
            KnownFailures.Read(file).Where(k => !slots.Contains(k)).Select(k => $"{Path.GetFileName(file)}: {k}")
                .Should().BeEmpty();
    }

    [Test]
    [TestCase("sword", new[] { "sword" }, false, SlotGrade.Correct, true)]
    [TestCase("axe", new[] { "sword" }, true, SlotGrade.Harmful, false)]
    [TestCase("axe", new[] { "sword", "LEAVE" }, false, SlotGrade.Harmful, false)]
    [TestCase("LEAVE", new[] { "LEAVE" }, true, SlotGrade.LeftFine, true)]
    [TestCase("LEAVE", new[] { "sword" }, false, SlotGrade.Missed, true)]
    [TestCase("LEAVE", new[] { "sword" }, true, SlotGrade.Missed, false)]
    [TestCase("ASK", new[] { "sword" }, false, SlotGrade.AskedUseful, true)]
    [TestCase("ASK", new[] { "LEAVE" }, true, SlotGrade.AskedNeedless, false)]
    [TestCase("ASK", new[] { "LEAVE" }, false, SlotGrade.AskedNeedless, true)]
    [TestCase("shield+sword", new[] { "shield+sword" }, true, SlotGrade.Correct, true)]
    [TestCase("sword", new[] { "shield+sword" }, true, SlotGrade.Harmful, false)]
    [TestCase("troll", new[] { "*" }, true, SlotGrade.DontCare, true)]
    public void GradesAnAnswer(string answer, string[] accept, bool strict, SlotGrade grade, bool passes)
    {
        var slot = new PronounSlot(0, "it", 0, accept, strict, "constructed");
        var resolution = answer switch
        {
            "LEAVE" => SlotResolution.Leave("test"),
            "ASK" => SlotResolution.Ask("test"),
            _ => SlotResolution.Of(answer.Split('+'), "test")
        };

        PronounGrading.Grade(slot, resolution).Should().Be(grade);
        PronounGrading.Passes(slot, grade).Should().Be(passes);
    }
}

/// <summary>
///     The reference design's rules, with Jev's answers made up: what each combination of answers must turn into.
///     No network.
/// </summary>
[TestFixture]
public class JevTwoCallResolverRuleTests
{
    private static readonly PronounCandidate Leaflet = new("leaflet", "leaflet", ["leaflet"], "the leaflet", false, false);
    private static readonly PronounCandidate Mailbox = new("mailbox", "mailbox", ["mailbox", "small mailbox"], "the mailbox", false, false);
    private static readonly PronounCandidate Candles = new("candles", "candles", ["candles", "pair of candles"], "the candles", false, true);
    private static readonly PronounCandidate Troll = new("troll", "troll", ["troll"], "the troll (he)", true, false);

    private static PronounCase Case(string command, params PronounCandidate[] candidates) =>
        new("t", "synthetic", "zork1", ["test"], null, null, null, [], "look", "West of House", command, null,
            candidates, []);

    private static async Task<IReadOnlyList<SlotResolution>> Resolve(PronounCase c, string choice, double confidence,
        double gameThing, Dictionary<string, double>? sets = null)
    {
        var jev = new FakeJev((key, q) => q.Type == "noul"
            ? new JevAnswer("noul", sets?.GetValueOrDefault(key.Split("__")[1]) ?? 0, null, null, null, "{}")
            : q.Criteria is IReadOnlyDictionary<string, string> o && o.ContainsKey("game_thing")
                ? new JevAnswer("choice", null, gameThing >= 0.5 ? "game_thing" : "not_a_thing", gameThing,
                    new Dictionary<string, double> { ["game_thing"] = gameThing }, "{}")
                : new JevAnswer("choice", null, choice, confidence, null, "{}"));
        return await new JevTwoCallResolver(jev).ResolveAsync(c, CancellationToken.None);
    }

    [Test]
    public async Task NamesTheObject_When_TheGateAndTheChoiceAgree()
    {
        var got = await Resolve(Case("read it", Leaflet, Mailbox), "leaflet", 0.95, 0.97);
        got.Single().Value.Should().Be("leaflet");
    }

    [Test]
    public async Task LeavesTheWord_When_TheGateSaysItIsNotAThing()
    {
        var got = await Resolve(Case("ha, I knew it", Leaflet, Mailbox), "leaflet", 0.95, 0.05);
        got.Single().Value.Should().Be("LEAVE");
    }

    [Test]
    public async Task Asks_When_JevLeansToAnObjectButIsUnsure()
    {
        var got = await Resolve(Case("close it", Leaflet, Mailbox), "leaflet", 0.55, 0.9);
        got.Single().Value.Should().Be("ASK");
    }

    [Test]
    public async Task LeavesTheWord_When_UnsureAndTheWordIsADemonstrative()
    {
        var got = await Resolve(Case("take that", Leaflet, Mailbox), "leaflet", 0.55, 0.9);
        got.Single().Value.Should().Be("LEAVE");
    }

    [Test]
    public async Task LeavesTheWord_When_ADemonstrativeIsFollowedByANoun()
    {
        var got = await Resolve(Case("open that small mailbox", Leaflet, Mailbox), "mailbox", 0.99, 0.99);
        got.Single().Why.Should().StartWith("rule: determiner");
    }

    [Test]
    public async Task OffersOnlyCreatures_ForHimAndHer()
    {
        var got = await Resolve(Case("give it to him", Leaflet, Mailbox), "leaflet", 0.95, 0.95);
        got.Select(r => r.Value).Should().Equal("leaflet", "LEAVE");
        got[1].Why.Should().Be("rule: nothing in scope to refer to");
    }

    [Test]
    public async Task NamesASet_ForThem()
    {
        var got = await Resolve(Case("drop them", Leaflet, Candles), "candles", 0.9, 0.9,
            new Dictionary<string, double> { ["leaflet"] = 0.8, ["candles"] = 0.9 });
        got.Single().Value.Should().Be("candles+leaflet");
    }

    [Test]
    public async Task LeavesThem_When_TheOnlyObjectIsSingular()
    {
        var got = await Resolve(Case("drop them", Leaflet, Troll), "leaflet", 0.9, 0.9,
            new Dictionary<string, double> { ["leaflet"] = 0.8 });
        got.Single().Value.Should().Be("LEAVE");
    }

    [Test]
    public async Task LeavesEveryWord_When_JevGivesNoAnswer()
    {
        var c = Case("read it", Leaflet, Mailbox);
        var got = await new JevTwoCallResolver(new FakeJev((_, _) => null)).ResolveAsync(c, CancellationToken.None);
        got.Single().Value.Should().Be("LEAVE");
    }

    private sealed class FakeJev(Func<string, JevQuestion, JevAnswer?> answer) : IJevClient
    {
        public Task<IReadOnlyDictionary<string, JevAnswer>?> AskAsync(string feature, object state,
            IReadOnlyDictionary<string, JevQuestion> questions, string? model = null,
            CancellationToken cancellationToken = default)
        {
            var answers = questions.ToDictionary(q => q.Key, q => answer(q.Key, q.Value));
            return Task.FromResult<IReadOnlyDictionary<string, JevAnswer>?>(answers.Values.Any(a => a is null)
                ? null
                : answers.ToDictionary(a => a.Key, a => a.Value!));
        }
    }
}
