namespace DeskDuck.Core.Features.Chat;

/// <summary>A chat service backed by a language model.</summary>
public interface IChatService
{
    /// <summary>Gets the configured model, used when no other model is selected.</summary>
    string DefaultModel { get; }

    /// <summary>Returns the names of the installed models. The list can be empty.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="ChatServiceException">The service is not available.</exception>
    Task<IReadOnlyList<string>> GetAvailableModelsAsync(CancellationToken cancellationToken = default);

    /// <summary>Sends the conversation to the model and streams its reply piece by piece.</summary>
    /// <param name="history">The conversation, ending with the newest user message.</param>
    /// <param name="model">The model to use, or <c>null</c> for <see cref="DefaultModel"/>.</param>
    /// <param name="cancellationToken">Stops the reply.</param>
    /// <exception cref="ChatServiceException">The service is not available or sent no reply.</exception>
    IAsyncEnumerable<string> StreamReplyAsync(
        IReadOnlyList<ChatMessage> history,
        string? model,
        CancellationToken cancellationToken = default);
}
