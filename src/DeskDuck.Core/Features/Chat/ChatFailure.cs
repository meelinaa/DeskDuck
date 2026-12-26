namespace DeskDuck.Core.Features.Chat;

/// <summary>
/// Why the chat service could not answer. These cases are expected, so they are return values and
/// not exceptions. The hierarchy is closed: a switch expression that forgets a case does not compile.
/// The view model decides how each case is explained to the user.
/// </summary>
public closed record class ChatFailure;

/// <summary>The service cannot be reached, for example because it is not running.</summary>
public sealed record ServiceUnavailable : ChatFailure;

/// <summary>The requested model is not installed.</summary>
/// <param name="Model">The name of the model.</param>
public sealed record ModelNotInstalled(string Model) : ChatFailure;

/// <summary>
/// The service runs on another computer, and its address uses http. Questions, answers and the
/// values of the tools would cross the network as plain text, so nothing was sent.
/// </summary>
/// <param name="Host">The other computer.</param>
public sealed record UnencryptedConnection(string Host) : ChatFailure;

/// <summary>The service was reached, but the reply failed or ended early.</summary>
public sealed record ReplyFailed : ChatFailure;

/// <summary>The reply was complete but contained no text.</summary>
public sealed record EmptyReply : ChatFailure;
