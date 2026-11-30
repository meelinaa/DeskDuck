using System.Diagnostics.CodeAnalysis;
using DeskDuck.Desktop.Features.Shell;
using DeskDuck.Desktop.Hosting;
using DeskDuck.Desktop.Platform;
using DeskDuck.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.UI.Xaml;
using Serilog;

namespace DeskDuck.Desktop;

/// <summary>
/// Starts and stops the application: single instance, logging, services and the overlay window.
/// </summary>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "Nobody disposes the application object; QuitAsync releases the field.")]
public sealed partial class App : Application
{
    private readonly AppPaths _paths = AppPaths.CreateDefault();
    private readonly SingleInstance _singleInstance = new("DeskDuck");

    private IHost? _host;
    private MainWindow? _window;
    private bool _isStopping;

    /// <summary>Initializes a new instance of the <see cref="App"/> class.</summary>
    public App()
    {
        InitializeComponent();

        // A second instance ends right away. It cannot use the same log file and would create
        // another one at every attempt.
        if (_singleInstance.IsFirst)
            AppLogging.Start(_paths.LogFile);

        UnhandledException += OnUnhandledException;
    }

    /// <inheritdoc/>
    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        // A second duck would compete with the first one for the hotkey and for every message.
        if (!_singleInstance.IsFirst)
        {
            await QuitAsync();
            return;
        }

        try
        {
            await StartAsync();
        }
#pragma warning disable CA1031 // Last stop before the user: explain every startup problem, then end.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Stopping the host also closes the window, which must not stop it a second time.
            _isStopping = true;
            Log.Fatal(ex, "DeskDuck could not be started");
            ErrorDialog.Show("DeskDuck konnte nicht gestartet werden.", ex, _paths);
            await StopHostAsync();
            await QuitAsync();
        }
    }

    private async Task StartAsync()
    {
        _host = DeskDuckHost.Build(_paths);

        // Reports all invalid settings together instead of failing at the first one.
        await _host.Services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);

        // The window comes first. It has to be listening before the services start sending
        // notifications; otherwise an early message or warning would be lost.
        _window = _host.Services.GetRequiredService<MainWindow>();
        _window.Closed += OnMainWindowClosed;
        _window.Activate();

        // If a service fails, the host stops. The window must not stay behind without a function.
        IHostApplicationLifetime lifetime = _host.Services.GetRequiredService<IHostApplicationLifetime>();
        lifetime.ApplicationStopping.Register(() => _window.DispatcherQueue.TryEnqueue(_window.Close));

        await _host.StartAsync();
    }

    /// <summary>
    /// Stops the services before the application ends, so the broker connection is closed
    /// properly and the last log entries are written.
    /// </summary>
    private async void OnMainWindowClosed(object sender, WindowEventArgs args)
    {
        if (_host is null)
            return;

        // Closing the last window would end the application immediately.
        args.Handled = true;

        if (_isStopping)
            return;

        _isStopping = true;
        _window?.AppWindow.Hide();

        // The host only stops on its own when a service has failed.
        bool hasServiceFailed = _host.Services
            .GetRequiredService<IHostApplicationLifetime>()
            .ApplicationStopping.IsCancellationRequested;

        Exception? error = await StopHostAsync();
        if (hasServiceFailed && error is not null)
            ErrorDialog.Show("DeskDuck wurde beendet, weil ein Dienst ausgefallen ist.", error, _paths);

        await QuitAsync();
    }

    /// <summary>Stops and releases the services.</summary>
    /// <returns>The problem, if there was one. Since .NET 11, this includes the error of a service
    /// that failed earlier.</returns>
    private async Task<Exception?> StopHostAsync()
    {
        if (_host is not { } host)
            return null;

        Exception? error = null;
        try
        {
            await host.StopAsync();
        }
#pragma warning disable CA1031 // The application ends either way.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Log.Error(ex, "A service failed or could not be stopped cleanly");
            error = ex;
        }

        _host = null;
        if (host is IAsyncDisposable disposable)
            await disposable.DisposeAsync();

        return error;
    }

    private async Task QuitAsync()
    {
        _singleInstance.Dispose();
        await Log.CloseAndFlushAsync();
        Exit();
    }

    private static void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        // Fail fast: continuing in an unknown state would be worse. "Handled" stays false on purpose.
        Log.Fatal(e.Exception, "Unhandled exception in the user interface");
        Log.CloseAndFlush();
    }
}
