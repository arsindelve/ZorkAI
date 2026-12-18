namespace ZorkAI.Jev;

/// <summary>
///     Where the TypeSafe API key lives, and the standard way to look it up.
/// </summary>
public static class JevApiKey
{
    /// <summary>Checked first, everywhere: local runs and self-hosted servers set this.</summary>
    public const string EnvironmentVariable = "TYPESAFE_API_KEY";

    /// <summary>The AWS Secrets Manager secret the deployed Lambdas read when the variable is unset.</summary>
    public const string SecretName = "TypeSafeApiKey";

    /// <summary>
    ///     A key provider for <see cref="JevClient" />: the environment variable, then (in cloud mode only)
    ///     the <see cref="SecretName" /> secret. Self-hosted mode has no AWS, so there an unset variable
    ///     simply means no key, and every Jev feature falls back.
    /// </summary>
    /// <param name="getSecret">Reads a secret by name, e.g. <c>ISecretsManager.GetSecret</c>.</param>
    /// <param name="selfHosted">True when running without AWS.</param>
    public static Func<Task<string?>> Provider(Func<string, Task<string>> getSecret, bool selfHosted) =>
        async () =>
        {
            var fromEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(fromEnvironment) || selfHosted)
                return fromEnvironment;

            return await getSecret(SecretName);
        };
}
