using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Infrastructure.Configuration;

namespace DeskDuck.Infrastructure.Settings;

/// <summary>
/// Stores the user's settings in a JSON file. It only contains values that differ from the
/// defaults, and secrets are encrypted. Sections this class does not know are kept.
/// </summary>
internal sealed class JsonSettingsRepository(AppPaths paths, ISecretProtector protector) : ISettingsRepository
{
    /// <summary>The prompt of all versions before the app had several languages.</summary>
    internal const string EarlierPrompt =
        "Du bist DeskDuck, eine freundliche und hilfsbereite KI in Gestalt einer Ente, die auf "
        + "dem Desktop des Nutzers lebt. Du beantwortest alle Fragen ausführlich, korrekt und "
        + "hilfreich – deine Enten-Persönlichkeit soll deine Antworten nie inhaltlich einschränken. "
        + "Gelegentlich, aber nicht in jeder Nachricht, baust du spielerisch enten-typische "
        + "Ausdrücke ein (z. B. 'Quack', 'schnatter schnatter', oder kleine Anspielungen aufs "
        + "Watscheln/Schwimmen), ohne dabei albern oder unprofessionell zu wirken. Antworte in der "
        + "Sprache, in der der Nutzer schreibt.";

    // Prevents two saves from using the same temporary file.
    private readonly Lock _saveLock = new();

    /// <inheritdoc/>
    public UserSettings Load() => Execute(() =>
    {
        JsonObject settings = ReadDefaults();
        SettingsDocument.Merge(settings, SettingsDocument.Read(paths.UserSettingsFile));

        foreach (string[] path in SettingsDocument.SecretPaths)
        {
            if (SettingsDocument.GetText(settings, path) is { } stored)
                SettingsDocument.SetText(settings, path, protector.Unprotect(stored) ?? string.Empty);
        }

        return settings.Deserialize(SettingsJsonContext.Default.UserSettings) ?? new UserSettings();
    });

    /// <inheritdoc/>
    public void Save(UserSettings settings)
    {
        lock (_saveLock)
        {
            Execute(() =>
            {
                // If the existing file cannot be read, this throws before anything is overwritten.
                JsonObject stored = SettingsDocument.Read(paths.UserSettingsFile);
                SettingsDocument.Merge(stored, Serialize(settings));
                SettingsDocument.RemoveDefaults(stored, ReadDefaults());

                // Every secret is part of the settings, so all of them come from the app and are
                // not encrypted yet, even if they look like it. Previously a password that started
                // with "dpapi:" was stored as it was, and it could not be read anymore.
                ProtectSecrets(stored, isPlainText: true);
                SettingsDocument.Write(paths.UserSettingsFile, stored);
                return true;
            });
        }
    }

    /// <summary>
    /// Updates a settings file of an earlier version. It contained a copy of all defaults and
    /// unencrypted secrets. Nothing is written when there is nothing to change.
    /// </summary>
    public void Upgrade()
    {
        lock (_saveLock)
        {
            Execute(() =>
            {
                JsonObject stored = SettingsDocument.Read(paths.UserSettingsFile);
                JsonNode before = stored.DeepClone();
                JsonObject defaults = ReadDefaults();
                SettingsDocument.Merge(defaults, CreateEarlierDefaults());
                SettingsDocument.RemoveDefaults(stored, defaults);
                ProtectSecrets(stored, isPlainText: false);

                if (!JsonNode.DeepEquals(before, stored))
                    SettingsDocument.Write(paths.UserSettingsFile, stored);

                return true;
            });
        }
    }

    /// <summary>
    /// Earlier versions copied this prompt to every settings file. There, it would look like a
    /// prompt of the user, and the chat would stay German in every language. Any other prompt is
    /// really from the user and is kept.
    /// </summary>
    private static JsonObject CreateEarlierDefaults() =>
        new() { ["Ollama"] = new JsonObject { ["Prompt"] = EarlierPrompt } };

    private static JsonObject Serialize(UserSettings settings) => SettingsDocument.Parse(
        JsonSerializer.Serialize(settings, SettingsJsonContext.Default.UserSettings), nameof(UserSettings));

    /// <summary>The shipped file only contains some of the defaults. The others are part of the code.</summary>
    private JsonObject ReadDefaults()
    {
        JsonObject defaults = Serialize(new UserSettings());
        SettingsDocument.Merge(defaults, SettingsDocument.Read(paths.DefaultSettingsFile));
        return defaults;
    }

    /// <param name="settings">The settings.</param>
    /// <param name="isPlainText">
    /// Whether no secret is encrypted yet. Otherwise, a secret that is already encrypted is kept.
    /// </param>
    private void ProtectSecrets(JsonObject settings, bool isPlainText)
    {
        if (!protector.IsAvailable)
            return;

        foreach (string[] path in SettingsDocument.SecretPaths)
        {
            if (SettingsDocument.GetText(settings, path) is { Length: > 0 } secret
                && (isPlainText || !protector.IsProtected(secret)))
            {
                SettingsDocument.SetText(settings, path, protector.Protect(secret));
            }
        }
    }

    private T Execute<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        // Encrypting can fail as well, for example with a temporary profile of Windows. Previously
        // that ended the app instead of showing a message.
        catch (Exception ex) when (ex
            is IOException
            or UnauthorizedAccessException
            or JsonException
            or ArgumentException
            or InvalidOperationException
            or CryptographicException)
        {
            throw new SettingsException($"{paths.UserSettingsFile}: {ex.Message}", ex);
        }
    }
}
