using DeskDuck.TestSupport;
using Microsoft.Win32;

namespace DeskDuck.Platform.Tests;

/// <summary>
/// Uses its own place in the registry. The real automatic start of the computer is never touched.
/// </summary>
public sealed class RegistryAutostartTests : IDisposable
{
    private const string Executable = @"C:\Program Files\DeskDuck\DeskDuck.exe";

    private readonly string _keyPath = $@"Software\DeskDuck.Tests\{Guid.NewGuid():N}";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);

    [Fact]
    public async Task AtFirst_ItIsOff()
    {
        Assert.False(await Create().IsEnabledAsync());
        Assert.False(await Create().SetEnabledAsync(false));
    }

    [Fact]
    public async Task TurningItOnAndOff_ChangesTheEntry()
    {
        Assert.True(await Create().SetEnabledAsync(true));
        Assert.True(await Create().IsEnabledAsync());

        // Without quotes, Windows could start "C:\Program.exe" instead.
        Assert.Equal($"\"{Executable}\"", ReadEntry());

        Assert.False(await Create().SetEnabledAsync(false));
        Assert.False(await Create().IsEnabledAsync());
        Assert.Null(ReadEntry());
    }

    [Fact]
    public async Task EntryForAnotherFolder_DoesNotCount()
    {
        await Create(@"D:\Old\DeskDuck.exe").SetEnabledAsync(true);
        Assert.False(await Create().IsEnabledAsync());

        Assert.True(await Create().SetEnabledAsync(true));
        Assert.Equal($"\"{Executable}\"", ReadEntry());
    }

    [Fact]
    public async Task Path_IgnoresUpperAndLowerCase()
    {
        await Create(Executable.ToUpperInvariant()).SetEnabledAsync(true);

        Assert.True(await Create().IsEnabledAsync());
    }

    // The entry itself stays the same when the user turns it off in the Task Manager. Previously
    // the app still showed "on", although Windows did not start it anymore.
    [Theory]
    [InlineData(new byte[] { 2, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 6, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 3, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 7, 0, 0, 0 }, false)]
    [InlineData(new byte[0], true)]
    public async Task ChoiceInTheTaskManager_IsRespected(byte[] state, bool isEnabled)
    {
        await Create().SetEnabledAsync(true);
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey($@"{_keyPath}\Explorer\StartupApproved\Run"))
            key.SetValue("DeskDuck", state, RegistryValueKind.Binary);

        Assert.Equal(isEnabled, await Create().IsEnabledAsync());

        // The app must not change a choice of the user. The caller gets the real state.
        Assert.Equal(isEnabled, await Create().SetEnabledAsync(true));
    }

    private RegistryAutostart Create(string executable = Executable) =>
        new(new ListLogger<RegistryAutostart>(), executable, _keyPath);

    private string? ReadEntry()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey($@"{_keyPath}\Run");
        return key?.GetValue("DeskDuck") as string;
    }
}
