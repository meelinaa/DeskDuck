using System.IO.Pipes;
using System.Text.Json;
using DeskDuck.Core.Features.LocalCommands;
using DeskDuck.Infrastructure.Configuration;

namespace DeskDuck.Infrastructure.LocalCommands;

/// <summary>Sends requests to the running app.</summary>
/// <param name="paths">The paths of the instance.</param>
public sealed class LocalCommandClient(AppPaths paths)
{
    /// <summary>The time to wait for the app. Long enough if it is busy with another request.</summary>
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Sends a request. Problems with the connection are part of the answer.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<LocalResponse> SendAsync(LocalRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            // With "current user only", the connection is refused if the pipe belongs to someone else.
            await using NamedPipeClientStream pipe = new(
                ".",
                LocalProtocol.GetPipeName(paths),
                PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(ConnectTimeout, cancellationToken);

            using CancellationTokenSource timeout =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(LocalProtocol.Timeout);

            await LocalProtocol.WriteAsync(pipe, request, LocalJsonContext.Default.LocalRequest, timeout.Token);
            return await LocalProtocol.ReadAsync(pipe, LocalJsonContext.Default.LocalResponse, timeout.Token);
        }
        catch (TimeoutException)
        {
            return new LocalResponse("DeskDuck is not running.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return new LocalResponse($"DeskDuck could not be reached: {ex.Message}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new LocalResponse("DeskDuck did not answer in time.");
        }
    }
}
