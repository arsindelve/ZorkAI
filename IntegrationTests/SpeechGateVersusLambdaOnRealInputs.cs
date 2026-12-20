using System.Text.Json;
using ChatLambda;
using Microsoft.Extensions.Logging;
using Moq;
using ZorkAI.Jev;

namespace IntegrationTests;

/// <summary>
///     Compares <see cref="SpeechGatedParseConversation" />'s Jev question with the production Floyd Lambda on
///     real player inputs taken from the Lambda's own logs (the <c>RewriteSecondPerson</c> invocations). Not a
///     pass/fail test: it writes one CSV row per input for a person to review.
///     <para>
///     Needs <c>TYPESAFE_API_KEY</c>, plus <c>JEV_INPUTS</c> (a JSON array of inputs) and <c>JEV_OUTPUT</c>
///     (the CSV to write). Optional: <c>JEV_MODEL</c> (default <see cref="SpeechGatedParseConversation.Model" />),
///     and <c>JEV_SKIP_LAMBDA=1</c> to ask only Jev, e.g. when comparing Jev models against a saved run.
///     </para>
/// </summary>
[TestFixture]
[Explicit("Calls Jev and the Floyd Lambda; needs TYPESAFE_API_KEY, JEV_INPUTS and JEV_OUTPUT")]
public class SpeechGateVersusLambdaOnRealInputs
{
    [Test]
    public async Task CompareOnRealInputs()
    {
        var key = Environment.GetEnvironmentVariable(JevApiKey.EnvironmentVariable);
        var inputsPath = Environment.GetEnvironmentVariable("JEV_INPUTS");
        var outputPath = Environment.GetEnvironmentVariable("JEV_OUTPUT");
        if (string.IsNullOrWhiteSpace(key) || inputsPath is null || outputPath is null)
            Assert.Ignore("TYPESAFE_API_KEY, JEV_INPUTS and JEV_OUTPUT must be set");

        var model = Environment.GetEnvironmentVariable("JEV_MODEL") ?? SpeechGatedParseConversation.Model;
        var skipLambda = Environment.GetEnvironmentVariable("JEV_SKIP_LAMBDA") == "1";

        var inputs = JsonSerializer.Deserialize<string[]>(await File.ReadAllTextAsync(inputsPath!))!;
        var jevClient = new JevClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) },
            () => Task.FromResult<string?>(key));
        var jev = new SpeechGatedParseConversation(Mock.Of<IParseConversation>(), jevClient, model);
        var lambda = new ParseConversation(null, Mock.Of<ILogger<ParseConversation>>());
        using var gate = new SemaphoreSlim(8);

        var rows = await Task.WhenAll(inputs.Select(async input =>
        {
            await gate.WaitAsync();
            try
            {
                var jevStarted = DateTime.UtcNow;
                var probability = await jev.SpeechProbability(input);
                var jevMs = (DateTime.UtcNow - jevStarted).TotalMilliseconds;

                string verdict = "", rewrite = "", lambdaMs = "";
                if (!skipLambda)
                {
                    var lambdaStarted = DateTime.UtcNow;
                    try
                    {
                        var (isConversational, response) = await lambda.ParseAsync(input);
                        verdict = isConversational ? "speech" : "not";
                        rewrite = response;
                    }
                    catch (Exception e)
                    {
                        verdict = "error";
                        rewrite = e.Message;
                    }

                    lambdaMs = (DateTime.UtcNow - lambdaStarted).TotalMilliseconds.ToString("0");
                }

                return new[]
                {
                    input, probability?.ToString("0.00") ?? "", model, verdict, rewrite, jevMs.ToString("0"), lambdaMs
                };
            }
            finally
            {
                gate.Release();
            }
        }));

        var csv = new[] { "input,jev_p,jev_model,lambda,lambda_rewrite,jev_ms,lambda_ms" }
            .Concat(rows.Select(r => string.Join(',', r.Select(Quote))));
        await File.WriteAllLinesAsync(outputPath!, csv);
        Console.WriteLine($"Wrote {rows.Length} rows to {outputPath}; {rows.Count(r => r[1] == "")} had no Jev answer");
    }

    private static string Quote(string value) =>
        "\"" + value.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
}
