using FluentAssertions;
using ZorkAI.OpenAI;

namespace UnitTests.SelfHosted;

/// <summary>
///     The take/drop list parser's tolerant output parsing — needed for self-hosted servers
///     (issue #383) that ignore or reject the JSON response format.
/// </summary>
public class TakeAndDropParseItemsTests
{
    [Test]
    public void Should_ParseCleanItemsObject()
    {
        OpenAITakeAndDropListParser.ParseItems("{\"items\": [\"lamp\", \"sword\"]}")
            .Should().BeEquivalentTo("lamp", "sword");
    }

    [Test]
    public void Should_ParseFencedItemsObject()
    {
        OpenAITakeAndDropListParser.ParseItems("```json\n{\"items\": [\"leaflet\"]}\n```")
            .Should().BeEquivalentTo("leaflet");
    }

    [Test]
    public void Should_ReturnEmpty_When_OutputIsUnusable()
    {
        OpenAITakeAndDropListParser.ParseItems("no json here").Should().BeEmpty();
        OpenAITakeAndDropListParser.ParseItems("{\"items\": \"not-an-array\"}").Should().BeEmpty();
        OpenAITakeAndDropListParser.ParseItems(null).Should().BeEmpty();
    }

    [Test]
    public void Should_DropNullAndBlankNames_When_TheModelReturnsThem() =>
        OpenAITakeAndDropListParser.ParseItems("{\"items\": [null, \"lamp\", \" \"]}").Should().Equal("lamp");

    [Test]
    public void Should_SayOneObjectIsWanted_When_TheModelSaysSo()
    {
        var answer = OpenAITakeAndDropListParser.ParseAnswer("{\"items\": [\"nasty knife\", \"rusty knife\"], \"one\": true}");

        answer.Names.Should().Equal("nasty knife", "rusty knife");
        answer.OneObject.Should().BeTrue();
    }

    [TestCase("{\"items\": [\"lamp\", \"sword\"], \"one\": false}")]
    [TestCase("{\"items\": [\"lamp\", \"sword\"]}")]
    [TestCase("{\"items\": [\"lamp\", \"sword\"], \"one\": null}")]
    public void Should_NotSayOneObjectIsWanted_When_TheModelDoesNot(string raw)
    {
        OpenAITakeAndDropListParser.ParseAnswer(raw).OneObject.Should().BeFalse();
    }
}
