namespace IntegrationTests.Evals;

/// <summary>Where the evals keep their files, found from wherever the test assembly is running.</summary>
public static class EvalPaths
{
    /// <summary>The repository root (the folder with <c>Zork.sln</c>), or null when the tests run outside a checkout.</summary>
    public static string? RepositoryRoot { get; } = FindRoot();

    /// <summary>The accepted baselines: committed, one file per fixture.</summary>
    public static string? Baselines =>
        RepositoryRoot is null ? null : Path.Combine(RepositoryRoot, "IntegrationTests", "Evals", "Baselines");

    /// <summary>Where a run's results are saved: <c>EVAL_OUT</c>, or <c>IntegrationTests/eval-results</c> (not committed).</summary>
    public static string? Results =>
        Environment.GetEnvironmentVariable("EVAL_OUT") is { Length: > 0 } chosen ? chosen
        : RepositoryRoot is null ? null
        : Path.Combine(RepositoryRoot, "IntegrationTests", "eval-results");

    private static string? FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "Zork.sln")))
                return directory.FullName;
        return null;
    }
}
