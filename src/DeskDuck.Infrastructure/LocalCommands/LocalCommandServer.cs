using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Principal;
using System.Text.Json;
using DeskDuck.Core.Features.LocalCommands;
using DeskDuck.Infrastructure.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Infrastructure.LocalCommands;

/// <summary>
/// Receives requests from other programs through a named pipe. Only programs of the same user
/// can connect, and the pipe cannot be reached over the network. Requests are handled one after
/// the other, and each one has a time limit, so a stuck program cannot block the others.
/// </summary>
internal sealed partial class LocalCommandServer(
    AppPaths paths,
    LocalRequestHandler handler,
    TimeProvider timeProvider,
    ILogger<LocalCommandServer> logger) : BackgroundService
{
    /// <summary>One for the current request and one for the next.</summary>
    private const int MaxInstances = 2;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private readonly ILogger _logger = logger;

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ReceiveAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // The application is stopping.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The app works without this, for example if another program uses the name.
                LogPipeUnavailable(ex);
                await Task.Delay(RetryDelay, timeProvider, stoppingToken)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task ReceiveAsync(CancellationToken stoppingToken)
    {
        NamedPipeServerStream next = CreatePipe(isFirst: true);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                bool isConnected = await WaitForConnectionAsync(next, stoppingToken);

                // The next pipe exists before this one is closed. In a gap between them, waiting
                // requests could get lost, and another program could take the name.
                await using NamedPipeServerStream current = next;
                next = CreatePipe(isFirst: false);
                if (isConnected)
                    await HandleAsync(current, stoppingToken);
            }
        }
        finally
        {
            await next.DisposeAsync();
        }
    }

    /// <summary>
    /// Waits for the next program. While an earlier request is handled, it can already connect and
    /// end again. That is normal and must not stop the server.
    /// </summary>
    private async Task<bool> WaitForConnectionAsync(NamedPipeServerStream pipe, CancellationToken stoppingToken)
    {
        try
        {
            await pipe.WaitForConnectionAsync(stoppingToken);
            return true;
        }
        catch (IOException ex)
        {
            LogConnectionLost(ex);
            return false;
        }
    }

    /// <summary>Creates an instance of the pipe.</summary>
    /// <param name="isFirst">
    /// Whether no instance of this app exists yet. Windows gives all instances of a name the
    /// access rules of the first one. Previously another user could create the name first and
    /// allow everyone; this app then joined it, and that user could send it requests. Now the
    /// first instance fails instead. Unix does not share these rules, and the option is not used.
    /// </param>
    private NamedPipeServerStream CreatePipe(bool isFirst) => new(
        LocalProtocol.GetPipeName(paths),
        PipeDirection.InOut,
        MaxInstances,
        PipeTransmissionMode.Byte,
        PipeOptions.Asynchronous
            | PipeOptions.CurrentUserOnly
            | (isFirst && OperatingSystem.IsWindows() ? PipeOptions.FirstPipeInstance : PipeOptions.None));

    /// <summary>
    /// Checks who has connected. On Windows, "current user only" only sets the access rules of the
    /// pipe; it does not check the other side. On Unix, .NET already checks it.
    /// </summary>
    private static bool IsSameUser(NamedPipeServerStream pipe) =>
        !OperatingSystem.IsWindows() || IsSameWindowsUser(pipe);

    [SupportedOSPlatform("windows")]
    private static bool IsSameWindowsUser(NamedPipeServerStream pipe)
    {
        try
        {
            SecurityIdentifier? client = null;
            pipe.RunAsClient(() =>
            {
                using WindowsIdentity identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
                client = identity.User;
            });

            using WindowsIdentity self = WindowsIdentity.GetCurrent();
            return client is not null && client == self.User;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or Win32Exception)
        {
            // Programs that do not reveal who they are, for example anonymous ones, are refused.
            return false;
        }
    }

    private async Task HandleAsync(NamedPipeServerStream pipe, CancellationToken stoppingToken)
    {
        if (!IsSameUser(pipe))
        {
            LogOtherUser();
            return;
        }

        using CancellationTokenSource timeout = new(LocalProtocol.Timeout, timeProvider);
        using CancellationTokenSource linked =
            CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeout.Token);

        try
        {
            LocalResponse response;
            try
            {
                response = handler.Handle(
                    await LocalProtocol.ReadAsync(pipe, LocalJsonContext.Default.LocalRequest, linked.Token));
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidDataException)
            {
                LogInvalidRequest(ex);
                response = new LocalResponse("The request is not valid.");
            }

            // The request may have ended the app. The other program still has to get its answer.
            await LocalProtocol.WriteAsync(pipe, response, LocalJsonContext.Default.LocalResponse, timeout.Token);
        }
        catch (Exception ex) when (
            ex is IOException or OperationCanceledException && !stoppingToken.IsCancellationRequested)
        {
            // The other program has ended or did not send a complete request.
            LogConnectionLost(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Requests from other programs cannot be received")]
    private partial void LogPipeUnavailable(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Another program sent an invalid request")]
    private partial void LogInvalidRequest(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A program of another user, or one that hides its user, was refused")]
    private partial void LogOtherUser();

    [LoggerMessage(Level = LogLevel.Debug, Message = "The connection to another program ended early")]
    private partial void LogConnectionLost(Exception exception);
}
