using System.ComponentModel.DataAnnotations;
using DeskDuck.Core.Common;

namespace DeskDuck.Infrastructure.Chat;

/// <summary>Settings of the local Ollama service. Bound to the "Ollama" section.</summary>
public sealed record OllamaOptions : IValidatableObject
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Ollama";

    /// <summary>The model that is preselected in the chat.</summary>
    [Required(AllowEmptyStrings = false)]
    public string Model { get; set; } = "llama3.2:latest";

    /// <summary>The address of the Ollama service.</summary>
    [Required(AllowEmptyStrings = false)]
    public string Url { get; set; } = "http://localhost:11434";

    /// <summary>
    /// Allows http to another computer. Questions, answers and the values of the tools can then be
    /// read by others on the network.
    /// </summary>
    public bool AllowUnencryptedNetwork { get; set; }

    /// <summary>
    /// The system prompt that describes the personality. <c>null</c> stands for the included one in
    /// the language of the app. Small models also answer in this language. An empty text turns the
    /// prompt off.
    /// </summary>
    public string? Prompt { get; set; }

    /// <summary>Returns whether the connection is encrypted, stays on this computer or was explicitly allowed.</summary>
    public bool IsConnectionAllowed() =>
        WebAddress.TryParse(Url, out Uri? address)
        && (address.Scheme == Uri.UriSchemeHttps || address.IsLoopback || AllowUnencryptedNetwork);

    /// <summary>Returns the computer of the service, for messages.</summary>
    public string GetHost() => WebAddress.TryParse(Url, out Uri? address) ? address.Host : Url;

    /// <inheritdoc/>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!WebAddress.TryParse(Url, out _))
        {
            yield return new ValidationResult(
                $"{nameof(Url)} must be a complete http or https address, for example http://localhost:11434.",
                [nameof(Url)]);
        }
    }
}
