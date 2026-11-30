using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using DeskDuck.Core.Features.LocalCommands;
using DeskDuck.Infrastructure.Configuration;

namespace DeskDuck.Infrastructure.LocalCommands;

/// <summary>
/// The messages between the app and other programs on this computer. Each message is JSON with
/// its length in front. The length is checked before anything is read.
/// </summary>
internal static class LocalProtocol
{
    /// <summary>The longest allowed message in bytes.</summary>
    internal const int MaxLength = 64 * 1024;

    /// <summary>The time limit for a complete request.</summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>Returns the name of the pipe that the app listens on.</summary>
    /// <param name="paths">The paths of the instance.</param>
    public static string GetPipeName(AppPaths paths) => $"{paths.InstanceName}.Commands";

    /// <summary>Sends a message.</summary>
    /// <param name="stream">The connection.</param>
    /// <param name="message">The message.</param>
    /// <param name="typeInfo">How the message is converted.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public static async Task WriteAsync<T>(
        Stream stream,
        T message,
        JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
    {
        byte[] content = JsonSerializer.SerializeToUtf8Bytes(message, typeInfo);
        if (content.Length > MaxLength)
            throw new InvalidDataException($"The message is longer than {MaxLength} bytes.");

        byte[] length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, content.Length);
        await stream.WriteAsync((byte[])[.. length, .. content], cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    /// <summary>Receives a message.</summary>
    /// <param name="stream">The connection.</param>
    /// <param name="typeInfo">How the message is converted.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="InvalidDataException">The message is too long or empty.</exception>
    public static async Task<T> ReadAsync<T>(
        Stream stream,
        JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
    {
        byte[] prefix = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(prefix, cancellationToken);

        int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is <= 0 or > MaxLength)
            throw new InvalidDataException($"A message must be between 1 and {MaxLength} bytes long.");

        byte[] content = new byte[length];
        await stream.ReadExactlyAsync(content, cancellationToken);
        return JsonSerializer.Deserialize(content, typeInfo)
            ?? throw new InvalidDataException("The message is empty.");
    }
}

/// <summary>Source-generated JSON code for requests and answers.</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LocalRequest))]
[JsonSerializable(typeof(LocalResponse))]
internal sealed partial class LocalJsonContext : JsonSerializerContext;
