using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using GameEngine.Pronouns;
using ZorkAI.Jev;

namespace IntegrationTests.Pronouns;

/// <summary>
///     Runs every corpus case through the engine's pronoun resolver (<see cref="EngineCorpusResolver" />). One test
///     per case, named after it and tagged with its categories, so a family can be run alone
///     (<c>--filter "TestCategory=reaction"</c>), plus a summary that prints the table by category. Run all of it with
///     <c>--filter "TestCategory=PronounCorpus"</c>: the test adapter skips an explicit fixture picked by name.
///     <para>
///         A harmful answer fails a case; so does any miss on a strict case. Failures listed in
///         <c>Corpus/known-failures.two-question.tsv</c> are reported as warnings instead, so the suite is a
///         regression gate: anything new is red. Remove a line once it passes. Needs <c>TYPESAFE_API_KEY</c>;
///         skipped without it. A full run takes about a minute: each case sends its questions to Jev in three
///         parallel requests.
///     </para>
/// </summary>
[TestFixture]
[Explicit("Calls the TypeSafe Jev API; needs TYPESAFE_API_KEY")]
[Category("PronounCorpus")]
[Parallelizable(ParallelScope.Children)]
public class PronounCorpusEngineTests
{
    private const string KnownFailuresFile = "known-failures.two-question.tsv";

    private static readonly SemaphoreSlim Throttle = new(16);
    private static readonly ConcurrentDictionary<string, Lazy<Task<IReadOnlyList<SlotResolution>>>> Answers = new();
    private static readonly Lazy<IReadOnlySet<(string, int)>> Known =
        new(() => KnownFailures.Read(Path.Combine(PronounCorpus.Directory, KnownFailuresFile)));

    private static readonly Lazy<IPronounCorpusResolver?> Resolver = new(() =>
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        return string.IsNullOrWhiteSpace(key)
            ? null
            : new EngineCorpusResolver(new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) },
                () => Task.FromResult<string?>(key)));
    });

    /// <summary>The game does not understand "them" yet, so its cases wait in the corpus until it does.</summary>
    private static IEnumerable<PronounCase> Understood =>
        PronounCorpus.All.Where(c => c.Slots.All(s => s.Word != "them"));

    public static IEnumerable<TestCaseData> Cases() =>
        Understood.Select(c =>
        {
            var data = new TestCaseData(c).SetName(c.Id);
            foreach (var category in c.Categories.Append(c.Source).Distinct())
                data = data.SetCategory(category);
            return data;
        });

    [TestCaseSource(nameof(Cases))]
    public async Task Case(PronounCase c)
    {
        var answers = await Resolve(c);
        var graded = Grade(c, answers);
        Console.WriteLine(Describe(c, graded));

        var failures = graded.Where(g => !g.Passes).ToList();
        var unknown = failures.Where(g => !Known.Value.Contains((c.Id, g.Slot.Index))).ToList();
        if (unknown.Count > 0)
            Assert.Fail(string.Join("\n", unknown.Select(Line)));
        if (failures.Count > 0)
            Assert.Warn("Known failure: " + string.Join("\n", failures.Select(Line)));
    }

    [Test]
    public async Task Summary()
    {
        var resolver = Resolver.Value ?? Ignore();
        var cases = Understood.ToList();
        var results = (await Task.WhenAll(cases.Select(async c => (c, graded: Grade(c, await Resolve(c))))))
            .SelectMany(x => x.graded.Select(g => (x.c, g)))
            .ToList();

        var report = new StringBuilder();
        report.AppendLine($"Pronoun corpus, {resolver.Name}: {cases.Count} cases, {results.Count} slots");
        var grades = Enum.GetValues<SlotGrade>();
        report.AppendLine("| category | slots | " + string.Join(" | ", grades) + " | failed |");
        var byCategory = results
            .SelectMany(r => r.c.Categories.Select(cat => (cat, r.g)))
            .GroupBy(x => x.cat)
            .OrderBy(g => g.Key == "real")
            .ThenBy(g => g.Key);
        foreach (var g in byCategory)
            report.AppendLine($"| {g.Key} | {g.Count()} | " +
                              string.Join(" | ", grades.Select(gr => g.Count(x => x.g.Grade == gr))) +
                              $" | {g.Count(x => !x.g.Passes)} |");
        report.AppendLine($"| all | {results.Count} | " +
                          string.Join(" | ", grades.Select(gr => results.Count(x => x.g.Grade == gr))) +
                          $" | {results.Count(x => !x.g.Passes)} |");

        var failed = results.Where(r => !r.g.Passes).ToList();
        var fixedNow = results.Where(r => r.g.Passes).Select(r => (r.c.Id, r.g.Slot.Index)).Where(Known.Value.Contains)
            .ToList();
        report.AppendLine();
        report.AppendLine($"Failures ({failed.Count}):");
        foreach (var (c, g) in failed)
            report.AppendLine($"  {(Known.Value.Contains((c.Id, g.Slot.Index)) ? "known" : "NEW  ")} {Line(g)}" +
                              $"   | {c.PreviousCommand} -> {Clip(c.PreviousResponse)}");
        if (fixedNow.Count > 0)
            report.AppendLine($"Known failures that now pass (remove them from {KnownFailuresFile}): " +
                              string.Join(", ", fixedNow.Select(k => $"{k.Item1}.{k.Item2}")));
        Console.WriteLine(report);

        // Every slot, for diffing one run (or one resolver) against another; the same format the known-failures
        // file takes, so a baseline is the failed rows of this file.
        var tsv = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"pronoun-corpus.{Slug(resolver.Name)}.tsv");
        await File.WriteAllLinesAsync(tsv, results.Select(r =>
            $"{r.c.Id}\t{r.g.Slot.Index}\t{r.g.Answer.Value}\t{r.g.Grade}\t{r.g.Slot.Word}\t{r.c.Command}\t{r.g.Answer.Why}"));
        TestContext.AddTestAttachment(tsv);

        failed.Where(r => !Known.Value.Contains((r.c.Id, r.g.Slot.Index))).Select(r => Line(r.g))
            .Should().BeEmpty("no failure may be new; see the report above");
    }

    private static async Task<IReadOnlyList<SlotResolution>> Resolve(PronounCase c)
    {
        var resolver = Resolver.Value ?? Ignore();
        return await Answers.GetOrAdd(c.Id, _ => new Lazy<Task<IReadOnlyList<SlotResolution>>>(async () =>
        {
            await Throttle.WaitAsync();
            try
            {
                return await resolver.ResolveAsync(c, CancellationToken.None);
            }
            finally
            {
                Throttle.Release();
            }
        })).Value;
    }

    private static IPronounCorpusResolver Ignore()
    {
        Assert.Ignore($"{JevApiKey.EnvironmentVariable} is not set.");
        return null!;
    }

    private sealed record Graded(PronounCase Case, PronounSlot Slot, SlotResolution Answer, SlotGrade Grade, bool Passes);

    private static IReadOnlyList<Graded> Grade(PronounCase c, IReadOnlyList<SlotResolution> answers)
    {
        answers.Should().HaveCount(c.Slots.Count, "the resolver must answer every pronoun in '{0}'", c.Command);
        return c.Slots.Zip(answers, (s, a) =>
        {
            var grade = PronounGrading.Grade(s, a);
            return new Graded(c, s, a, grade, PronounGrading.Passes(s, grade));
        }).ToList();
    }

    private static string Line(Graded g) =>
        $"{g.Case.Id}.{g.Slot.Index} [{g.Slot.Word}] '{g.Case.Command}': {g.Grade}, gave {g.Answer.Value} " +
        $"({g.Answer.Why}); right: {string.Join(" | ", g.Slot.Accept)}";

    private static string Describe(PronounCase c, IReadOnlyList<Graded> graded) =>
        $"> {c.PreviousCommand}\n{Clip(c.PreviousResponse, 300)}\n> {c.Command}\n" +
        string.Join("\n", graded.Select(Line));

    private static string Clip(string text, int length = 100)
    {
        var flat = text.ReplaceLineEndings(" ").Trim();
        return flat.Length <= length ? flat : flat[..length] + "...";
    }

    private static string Slug(string name) => Regex.Replace(name, "[^A-Za-z0-9.]+", "-").Trim('-');
}

/// <summary>
///     Reads a known-failures file: one failing slot per line, <c>case id</c> TAB <c>slot index</c>, then anything
///     (the answer it gave and why, for the reader). Lines starting with <c>#</c> are comments.
/// </summary>
public static class KnownFailures
{
    public static IReadOnlySet<(string CaseId, int SlotIndex)> Read(string path) =>
        !File.Exists(path)
            ? new HashSet<(string, int)>()
            : File.ReadLines(path)
                .Where(l => l.Trim().Length > 0 && !l.StartsWith('#'))
                .Select(l => l.Split('\t'))
                .Select(p => (p[0], int.Parse(p[1])))
                .ToHashSet();
}
