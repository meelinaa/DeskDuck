namespace DeskDuck.Core.Features.Chat;

/// <summary>The next part of a reply, or the reason why it ended. A failure is always the last update.</summary>
public union ChatUpdate(ReplyText, ChatFailure);

/// <summary>More text of a reply.</summary>
/// <param name="Text">The text to append.</param>
public sealed record ReplyText(string Text);
