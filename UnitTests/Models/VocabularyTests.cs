using Model;

namespace UnitTests.Models;

[TestFixture]
public class VocabularyTests
{
    [TestCase("tie", "fasten")]
    [TestCase("fasten", "attach")]
    [TestCase("put", "insert")]
    [TestCase("PUT", " place ")]
    [TestCase("turn", "set")]
    [TestCase("open", "open")]
    public void Should_BeTheSameVerb(string one, string other) =>
        Vocabulary.SameVerb(one, other).Should().BeTrue();

    // SHUT is TURN in the original's grammar and CLOSE in this engine's, so it is grouped with neither.
    [TestCase("turn", "shut")]
    [TestCase("tie", "untie")]
    [TestCase("put", "take")]
    [TestCase("open", null)]
    public void Should_NotBeTheSameVerb(string one, string? other) =>
        Vocabulary.SameVerb(one, other).Should().BeFalse();

    [TestCase("in", "into")]
    [TestCase("inside", "in")]
    [TestCase("with", "using")]
    [TestCase("on", "onto")]
    public void Should_BeTheSamePreposition(string one, string other) =>
        Vocabulary.SamePreposition(one, other).Should().BeTrue();

    [TestCase("in", "on")]
    [TestCase("with", "to")]
    public void Should_NotBeTheSamePreposition(string one, string other) =>
        Vocabulary.SamePreposition(one, other).Should().BeFalse();

    [TestCase("insert", "put")]
    [TestCase("Put", "put")]
    [TestCase("frobnicate", "frobnicate")]
    public void Should_ReadAVerbAsTheFirstOfItsGroup(string verb, string read) =>
        Vocabulary.VerbAsRead(verb).Should().Be(read);
}
