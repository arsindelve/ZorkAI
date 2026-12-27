using GameEngine;
using Model.AIParsing;
using Moq;
using ZorkOne.GlobalCommand;

namespace IntegrationTests.Parser;

/// <summary>
///     Keeps the parser's real-input cases sound, and the grader honest, without calling the parser.
/// </summary>
[TestFixture]
public class ParserCorpusIntegrityTests
{
    [Test]
    public void Should_GiveEveryCaseAnIdOfItsOwn_AndAnInputOfItsOwn()
    {
        ParserCorpus.Cases.Should().NotBeEmpty();
        ParserCorpus.Cases.Select(c => c.Id).Should().OnlyHaveUniqueItems();
        ParserCorpus.Cases.Select(c => c.Input).Should().OnlyHaveUniqueItems();
    }

    [Test]
    public void Should_NameARealRoom_AndAnIntentAndDirectionTheParserCanGive()
    {
        foreach (var parserCase in ParserCorpus.Cases)
        {
            ParserCorpus.RoomType(parserCase).Should().NotBeNull($"{parserCase.Id} names the room {parserCase.Room}");
            ParserCorpus.Intents.Should().Contain(parserCase.Intent, parserCase.Id);
            if (parserCase.Direction is not null)
                ParserCorpus.Directions.Should().Contain(parserCase.Direction, parserCase.Id);
        }
    }

    [Test]
    public void Should_SayWhatIsExpected_ForEachKindOfIntent()
    {
        foreach (var c in ParserCorpus.Cases)
        {
            (c.Intent == "move").Should().Be(c.Direction is not null, $"{c.Id}: a move, and only a move, has a direction");
            (c.Intent == "act").Should().Be(c.Verbs is not null, $"{c.Id}: an act, and only an act, lists its verbs");
            if (c.Intent is "act" or "take" or "drop" or "goto")
                c.Nouns.Should().NotBeNullOrEmpty($"{c.Id} needs its nouns");
            (c.Prepositions is not null).Should().Be(c is { Intent: "act", Nouns.Count: 2 },
                $"{c.Id}: two nouns in an act, and only that, need a preposition");
            foreach (var accepted in c.Nouns ?? [])
                accepted.Should().NotBeEmpty().And.OnlyContain(n => n == n.ToLowerInvariant().Trim(), c.Id);
        }
    }

    [Test]
    public void Should_HoldOnlyCommandsThatReachTheAiParser()
    {
        // A command the game answers by itself (a direction, "look", "inventory") never costs a parser call,
        // so a case for one would measure nothing.
        var parser = new IntentParser(Mock.Of<IAIParser>(), new ZorkOneGlobalCommandFactory());

        foreach (var c in ParserCorpus.Cases)
        {
            parser.DetermineSystemIntentType(c.Input).Should().BeNull($"{c.Id} '{c.Input}' is a system command");
            parser.DetermineGlobalIntentType(c.Input).Should().BeNull($"{c.Id} '{c.Input}' is a global command");
        }
    }

    [Test]
    public void Should_ComeFromThePublishedCorpusOfRealTurns()
    {
        // No new player text is published here: every input is already in the pronoun corpus.
        var published = Pronouns.PronounCorpus.Real
            .SelectMany(c => new[] { c.Command, c.PreviousCommand }.Concat(c.Earlier.Select(e => e.Command)))
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!.Trim().ToLowerInvariant())
            .ToHashSet();

        ParserCorpus.Cases.Select(c => c.Input).Where(i => !published.Contains(i)).Should().BeEmpty();
    }

    private static readonly ParserCase TwoNouns = new("t", "smash the mailbox with a machete", "WestOfHouse", "act", null,
        ["smash", "hit"], [["mailbox", "small mailbox"], ["machete"]], ["with"], "two nouns");

    private static readonly ParserCase Move = new("m", "i walk west", "Kitchen", "move", "west", null, null, null, "movement");

    [Test]
    public void Should_FindNothingWrong_When_TheAnswerIsTheExpectedParse()
    {
        ParserCorpus.Problems(TwoNouns,
                "<intent>act</intent>\n<verb>Smash</verb>\n<noun>the small  mailbox</noun>\n<noun>machete</noun>\n<preposition>with</preposition>")
            .Should().BeEmpty();
        ParserCorpus.Problems(Move, "<intent>move</intent>\n<verb>walk</verb>\n<direction>west</direction>").Should().BeEmpty();
    }

    [TestCase("", "no answer")]
    [TestCase("<intent>take</intent><verb>smash</verb><noun>mailbox</noun><noun>machete</noun><preposition>with</preposition>", "intent is 'take'")]
    [TestCase("<intent>act</intent><verb>open</verb><noun>mailbox</noun><noun>machete</noun><preposition>with</preposition>", "verb is 'open'")]
    [TestCase("<intent>act</intent><verb>smash</verb><noun>mailbox</noun><preposition>with</preposition>", "no noun is any of: machete")]
    [TestCase("<intent>act</intent><verb>smash</verb><noun>mailbox</noun><noun>machete</noun><noun>house</noun><preposition>with</preposition>", "unexpected noun: house")]
    [TestCase("<intent>act</intent><verb>smash</verb><noun>mailbox</noun><noun>machete</noun><preposition>on</preposition>", "preposition is 'on'")]
    [TestCase("<intent>act</intent><verb>smash</verb><noun>mailbox</noun><noun>machete</noun>", "preposition is ''")]
    public void Should_SayWhatIsWrong_When_TheAnswerIsNotTheExpectedParse(string answer, string problem)
    {
        ParserCorpus.Problems(TwoNouns, answer).Should().ContainSingle().Which.Should().Contain(problem);
    }

    [Test]
    public void Should_NotLetOneNounStandForTwo()
    {
        ParserCorpus.Problems(TwoNouns,
                "<intent>act</intent><verb>smash</verb><noun>mailbox</noun><noun>mailbox</noun><preposition>with</preposition>")
            .Should().HaveCount(2).And.Contain(p => p.Contains("machete")).And.Contain("unexpected noun: mailbox");
    }

    [Test]
    public void Should_SayTheDirectionIsWrong_When_AMoveGoesTheWrongWay()
    {
        ParserCorpus.Problems(Move, "<intent>move</intent><direction>east</direction>")
            .Should().ContainSingle().Which.Should().Contain("direction is 'east'");
    }
}
