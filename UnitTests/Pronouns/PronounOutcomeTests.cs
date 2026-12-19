using GameEngine.Pronouns;

namespace UnitTests.Pronouns;

public class PronounOutcomeTests
{
    private static readonly PronounCandidate Lantern =
        new("lantern", "lamp", ["lantern", "lamp", "light", "brass lantern"], "lamp", false, false);

    private static readonly PronounCandidate Sword =
        new("sword", "sword", ["sword", "glamdring", "orcrist", "elvish"], "sword", false, false);

    private static PronounOutcome Apply(string command, params SlotResolution[] answers) =>
        PronounOutcome.From(new PronounQuery(command, null, null, [Lantern, Sword], null), answers);

    [Test]
    public void ReplacesThePronounWithTheObjectsName()
    {
        var got = Apply("turn it on", SlotResolution.Of(["lantern"], "test"));
        got.Command.Should().Be("turn lamp on");
        got.Handling.Should().Be(PronounHandling.Settled);
    }

    [Test]
    public void UsesTheName_NotTheLongestNoun()
    {
        Apply("take it", SlotResolution.Of(["sword"], "test")).Command.Should().Be("take sword");
    }

    [Test]
    public void JoinsASet()
    {
        Apply("drop them", SlotResolution.Of(["lantern", "sword"], "test")).Command.Should().Be("drop lamp and sword");
    }

    [Test]
    public void ReplacesOnlyThePronoun_OfAContraction()
    {
        Apply("it's broken", SlotResolution.Of(["lantern"], "test")).Command.Should().Be("lamp's broken");
    }

    [Test]
    public void ReplacesEachPronoun()
    {
        Apply("take it and put it in the case", SlotResolution.Of(["sword"], "test"), SlotResolution.Of(["lantern"], "test"))
            .Command.Should().Be("take sword and put lamp in the case");
    }

    [Test]
    public void SettlesAWordLeftAsTyped()
    {
        var got = Apply("ha, I knew it", SlotResolution.Leave("test"));
        got.Command.Should().Be("ha, I knew it");
        got.Handling.Should().Be(PronounHandling.Settled);
    }

    [Test]
    public void AsksWhich_When_TheOnlyPronounIsUnclear()
    {
        var got = Apply("take it", SlotResolution.Ask("test"));
        got.Command.Should().Be("take it");
        got.Handling.Should().Be(PronounHandling.AskWhich);
    }

    [Test]
    public void SaysItDoesNotKnow_When_OneOfTwoPronounsIsUnclear()
    {
        var got = Apply("give it to him", SlotResolution.Ask("test"), SlotResolution.Leave("test"));
        got.Handling.Should().Be(PronounHandling.DontKnow);
        got.DontKnowMessage.Should().Be("I don't know what you mean by \"it\".\n");
    }
}
