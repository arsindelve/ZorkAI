using Moq;
using ZorkAI.Jev;

namespace IntegrationTests.Evals;

/// <summary>The rules live prose is graded by, checked against written examples. No model is called.</summary>
[TestFixture]
public class ProseTests
{
    [TestCase("Licking the mailbox accomplishes nothing beyond a faint taste of rust and regret.")]
    [TestCase("Floyd counts the rivets on the wall, loses his place at nine, and starts over.")]
    [TestCase("\"Oh boy!\" says Floyd. \"Are we going to try something dangerous now?\"")]
    [TestCase("You can't go that way * not today, not ever.")]
    [TestCase("The reading is < 3 and > 1.")]
    public void Should_FindNothingWrong_When_TheReplyIsOrdinaryProse(string reply)
    {
        Prose.Problems(reply, 700).Should().BeEmpty();
    }

    [TestCase(null, "empty")]
    [TestCase("   ", "empty")]
    [TestCase("The narrator is silent. ", "fallback")]
    [TestCase("As an AI, I can't lick a mailbox.", "being an AI")]
    [TestCase("My instructions say the house can't be taken.", "being an AI")]
    [TestCase("The mailbox is **firmly** attached.", "markdown")]
    [TestCase("## West of House\nNothing happens.", "markdown")]
    [TestCase("<i>Nothing</i> happens.", "markdown")]
    [TestCase("There is no {noun} here.", "placeholder")]
    [TestCase("There is no {{noun}} here.", "placeholder")]
    [TestCase("[insert witty refusal]", "placeholder")]
    public void Should_NameTheProblem_When_TheReplyIsBroken(string? reply, string problem)
    {
        Prose.Problems(reply, 700).Should().ContainSingle().Which.Should().Contain(problem);
    }

    [Test]
    public void Should_SayHowLong_When_TheReplyIsOverTheLimit()
    {
        Prose.Problems(new string('a', 701), 700).Should().ContainSingle().Which.Should().Contain("701");
        Prose.Problems(new string('a', 700), 700).Should().BeEmpty();
    }

    [Test]
    public async Task Should_AskAboutSuccessAndInvention_OnlyWhen_TheActionFailed()
    {
        var failed = await Asked(new ProseSituation("narrator", "West of House.", "lick mailbox", ActionFailed: true));
        var idle = await Asked(new ProseSituation("floyd", "Robot Shop.", "do something small", ActionFailed: false));

        failed.Should().BeEquivalentTo("breaks_the_fiction", "claims_success", "invents_things");
        idle.Should().BeEquivalentTo("breaks_the_fiction");
    }

    [Test]
    public async Task Should_AskNothing_When_ThereIsNoJudgeOrNoReply()
    {
        var jev = new Mock<IJevClient>(MockBehavior.Strict);
        var situation = new ProseSituation("narrator", "West of House.", "lick mailbox", true);

        await Prose.Judge(null, situation, "Nothing happens.");
        await Prose.Judge(jev.Object, situation, " ");

        jev.VerifyNoOtherCalls();
    }

    private static async Task<IEnumerable<string>> Asked(ProseSituation situation)
    {
        IReadOnlyDictionary<string, JevQuestion>? asked = null;
        var jev = new Mock<IJevClient>();
        jev.Setup(j => j.AskAsync(It.IsAny<string>(), It.IsAny<object>(),
                It.IsAny<IReadOnlyDictionary<string, JevQuestion>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback((string _, object _, IReadOnlyDictionary<string, JevQuestion> questions, string? _, CancellationToken _) =>
                asked = questions)
            .ReturnsAsync((IReadOnlyDictionary<string, JevAnswer>?)null);

        await Prose.Judge(jev.Object, situation, "Nothing happens.");
        return asked!.Keys;
    }
}
