namespace DeskDuck.Core.Features.Chat;

/// <summary>
/// The next part of a reply, a value the model asks for, or the reason why the reply ended. A
/// failure is always the last update.
/// </summary>
public union ChatUpdate(ReplyText, ToolStarted, ChatFailure);

/// <summary>More text of a reply.</summary>
/// <param name="Text">The text to append.</param>
public sealed record ReplyText(string Text);

/// <summary>The model asks for a value.</summary>
/// <param name="Name">The name of the value for the user.</param>
public sealed record ToolStarted(string Name);
