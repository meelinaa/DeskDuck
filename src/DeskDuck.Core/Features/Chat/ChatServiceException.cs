namespace DeskDuck.Core.Features.Chat;

/// <summary>
/// The chat service could not answer. The message is written for the user and can be shown as it is.
/// </summary>
public sealed class ChatServiceException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="ChatServiceException"/> class.</summary>
    public ChatServiceException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ChatServiceException"/> class.</summary>
    /// <param name="message">A message for the user.</param>
    public ChatServiceException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ChatServiceException"/> class.</summary>
    /// <param name="message">A message for the user.</param>
    /// <param name="innerException">The technical cause.</param>
    public ChatServiceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
