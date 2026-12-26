using DeskDuck.Core.Features.Settings;

namespace DeskDuck.TestSupport;

/// <summary>A settings repository without a file.</summary>
public sealed class FakeSettingsRepository : ISettingsRepository
{
    public UserSettings Stored { get; set; } = new();

    /// <summary>When set, loading and saving fail.</summary>
    public SettingsException? Error { get; set; }

    public int SaveCount { get; private set; }

    public UserSettings Load() => Error is null ? Stored : throw Error;

    public void Save(UserSettings settings)
    {
        if (Error is not null)
            throw Error;

        Stored = settings;
        SaveCount++;
    }
}
