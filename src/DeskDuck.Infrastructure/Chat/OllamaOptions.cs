using System.ComponentModel.DataAnnotations;

namespace DeskDuck.Infrastructure.Chat;

/// <summary>Settings of the local Ollama service. Bound to the "Ollama" section.</summary>
public sealed record OllamaOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Ollama";

    /// <summary>The model that is preselected in the chat.</summary>
    [Required(AllowEmptyStrings = false)]
    public string Model { get; set; } = "llama3.2:latest";

    /// <summary>The address of the Ollama service.</summary>
    [Required(AllowEmptyStrings = false)]
    [Url]
    public string Url { get; set; } = "http://localhost:11434";

    /// <summary>The system prompt that describes the duck's personality. It can be empty.</summary>
    public string Prompt { get; set; } = string.Empty;
}
