using System.Reflection;
using ZorkAI.OpenAI;

namespace UnitTests;

[TestFixture]
public class AiModelsTests
{
    private static readonly DateOnly Shutdown = new(2027, 1, 14);

    [Test]
    public void RetiringWithin_Should_ReportAModelInUse_When_ItShutsDownInsideTheWindow()
    {
        var models = new Dictionary<string, string> { ["narrator"] = "gpt-4o", ["hints"] = "gpt-5.6-terra" };

        AiModels.RetiringWithin(new DateOnly(2026, 12, 15), 30, models)
            .Should().Equal(("narrator", "gpt-4o", Shutdown));
    }

    [Test]
    public void RetiringWithin_Should_ReportNothing_When_TheShutdownIsBeyondTheWindow()
    {
        var models = new Dictionary<string, string> { ["narrator"] = "gpt-4o" };

        AiModels.RetiringWithin(new DateOnly(2026, 12, 14), 30, models).Should().BeEmpty();
    }

    [Test]
    public void RetiringWithin_Should_ReportAModel_When_ItHasAlreadyShutDown()
    {
        var models = new Dictionary<string, string> { ["blather"] = "gpt-4" };

        AiModels.RetiringWithin(new DateOnly(2027, 6, 1), 30, models)
            .Should().Equal(("blather", "gpt-4", AiModels.Retirements["gpt-4"]));
    }

    [Test]
    public void RetiringWithin_Should_ListEachFeature_InNameOrder()
    {
        var models = new Dictionary<string, string> { ["parser"] = "gpt-4o-mini", ["narrator"] = "gpt-4o" };

        AiModels.RetiringWithin(new DateOnly(2027, 1, 1), 30, models)
            .Select(due => due.Feature).Should().Equal("narrator", "parser");
    }

    [Test]
    public void InUse_Should_IncludeEveryOpenAiServedModel()
    {
        // A model constant missing from InUse would never be date-checked. Only the self-hosted
        // default is exempt, because OpenAI never serves those calls.
        var constants = typeof(AiModels)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field is { IsLiteral: true } && field.FieldType == typeof(string))
            .Where(field => field.Name != nameof(AiModels.SelfHostedDefault))
            .Select(field => (string)field.GetRawConstantValue()!);

        AiModels.InUse.Values.Should().Contain(constants);
    }

    [Test]
    public void TheFeatures_Should_CallTheModelsListedForThem()
    {
        new OpenAIParser(null, Mock.Of<IChatCompletionClient>()).LanguageModel.Should().Be(AiModels.CommandParser);
        OpenAiHintOracle.DefaultModel.Should().Be(AiModels.HintOracle);
    }
}
