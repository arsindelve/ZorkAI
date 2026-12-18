#:project ../ZorkAI.OpenAI/ZorkAI.OpenAI.csproj
#:property PublishAot=false

// Fails when an OpenAI model the game uses shuts down within AiModels.WarningDays days, or when a
// model id is written anywhere in production code except ZorkAI.OpenAI/AiModels.cs (where the
// dates are checked). Run by .github/workflows/model-retirement.yml on every push, pull request
// and daily. Locally: dotnet run scripts/check-model-retirement.cs   (from the repository root)
using System.Text.RegularExpressions;
using ZorkAI.OpenAI;

var failed = false;
var today = DateOnly.FromDateTime(DateTime.UtcNow);

var due = AiModels.RetiringWithin(today);
if (due.Count == 0)
{
    Console.WriteLine($"OK: no model in use shuts down within {AiModels.WarningDays} days of {today:yyyy-MM-dd}.");
}
else
{
    failed = true;
    Console.WriteLine($"Models that shut down within {AiModels.WarningDays} days of {today:yyyy-MM-dd}:");
    foreach (var (feature, model, shutdown) in due)
    {
        var state = shutdown <= today
            ? "ALREADY SHUT DOWN"
            : $"shuts down in {shutdown.DayNumber - today.DayNumber} days";
        Console.WriteLine($"  {feature}: {model} ({state}, {shutdown:yyyy-MM-dd})");
    }

    Console.WriteLine("Move each one to a current model in ZorkAI.OpenAI/AiModels.cs, and re-test what it drives.");
}

// A model id literal outside AiModels.cs would escape the date check above.
var modelId = new Regex("\"(gpt-[0-9][^\"]*|o[1-9](-[a-z0-9.-]+)?)\"");
var skipped = new[] { "bin", "obj", "node_modules", ".git", ".claude", "zork1", "planetfall-source" };
var stray = Directory.EnumerateFiles(".", "*.cs", SearchOption.AllDirectories)
    .Where(path =>
    {
        var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return !parts.Any(part => skipped.Contains(part) || part.Contains("Test", StringComparison.Ordinal))
               && Path.GetFileName(path) != "AiModels.cs"
               && parts.FirstOrDefault(part => part is not ".") != "scripts";
    })
    .SelectMany(path => File.ReadLines(path).Select((line, index) => (path, line, number: index + 1)))
    .Where(found => modelId.IsMatch(found.line) && !found.line.TrimStart().StartsWith("//"))
    .ToList();

if (stray.Count > 0)
{
    failed = true;
    Console.WriteLine("Model ids outside ZorkAI.OpenAI/AiModels.cs (add them there and reference the constant):");
    foreach (var (path, line, number) in stray)
        Console.WriteLine($"  {path}:{number}: {line.Trim()}");
}

return failed ? 1 : 0;
