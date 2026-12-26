namespace DeskDuck.Core.Features.Chat;

/// <summary>
/// A value that the language model can ask for while it answers. Tools must only read. The model
/// decides when to use them, and it can be wrong.
/// </summary>
public interface IChatTool
{
    /// <summary>Gets the name for the model.</summary>
    string Name { get; }

    /// <summary>Gets the description for the model. It decides when the model uses the tool.</summary>
    string Description { get; }

    /// <summary>Gets the parameters. All of them are optional texts.</summary>
    IReadOnlyList<ChatToolParameter> Parameters { get; }

    /// <summary>Gets the name for the user in the current language.</summary>
    string DisplayName { get; }

    /// <summary>
    /// Returns whether a question could need this value. The model only gets to know the tools
    /// that fit. Small models otherwise use a tool for every question. Asked for the capital of
    /// France, they request the weather there.
    /// </summary>
    /// <param name="question">The question of the user, in any language of the app.</param>
    bool IsRelevant(string question);

    /// <summary>Reads the value.</summary>
    /// <param name="arguments">The parameters that the model has filled in.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The value as text for the model.</returns>
    Task<string> RunAsync(IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken);
}

/// <summary>A parameter of a tool.</summary>
/// <param name="Name">The name.</param>
/// <param name="Description">The description for the model.</param>
public sealed record ChatToolParameter(string Name, string Description);
