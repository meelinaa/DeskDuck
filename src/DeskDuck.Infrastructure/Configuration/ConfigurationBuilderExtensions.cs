using System.Reflection;
using Microsoft.Extensions.Configuration;

namespace DeskDuck.Infrastructure.Configuration;

/// <summary>Defines where the configuration comes from.</summary>
public static class ConfigurationBuilderExtensions
{
    /// <summary>The prefix of environment variables that belong to the application.</summary>
    public const string EnvironmentVariablePrefix = "DESKDUCK_";

    /// <summary>
    /// Adds all configuration sources. Later sources win: shipped defaults, the user's settings,
    /// .NET user secrets, environment variables (for example <c>DESKDUCK_RabbitMQ__Password</c>).
    /// Secrets therefore never have to be written to a settings file.
    /// </summary>
    /// <param name="builder">The configuration builder.</param>
    /// <param name="paths">The settings files.</param>
    /// <param name="userSecretsAssembly">The assembly that defines the user secrets ID.</param>
    /// <returns>The same builder.</returns>
    public static IConfigurationBuilder AddDeskDuckConfiguration(
        this IConfigurationBuilder builder,
        AppPaths paths,
        Assembly userSecretsAssembly)
    {
        ArgumentNullException.ThrowIfNull(paths);

        return builder
            .AddJsonFile(paths.DefaultSettingsFile, optional: false, reloadOnChange: false)
            .AddJsonFile(paths.UserSettingsFile, optional: true, reloadOnChange: true)
            .AddUserSecrets(userSecretsAssembly, optional: true)
            .AddEnvironmentVariables(EnvironmentVariablePrefix);
    }
}
