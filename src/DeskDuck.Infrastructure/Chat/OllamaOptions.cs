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
    /// The system prompt that describes the personality. <c>null</c> stands for the included one in
    /// the language of the app. Small models also answer in this language. An empty text turns the
    /// prompt off.
    /// </summary>
    public string? Prompt { get; set; }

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
