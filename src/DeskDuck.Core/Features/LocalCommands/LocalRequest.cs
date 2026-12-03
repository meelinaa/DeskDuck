using System.Text.Json.Serialization;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Shell;

namespace DeskDuck.Core.Features.LocalCommands;

/// <summary>
/// A request from another program of the same user on this computer, for example from the command
/// line. As JSON, each request contains its type. The serializer finds the types on its own,
/// because the hierarchy is closed.
/// </summary>
[JsonPolymorphic(InferClosedTypePolymorphism = true)]
public closed record class LocalRequest;

/// <summary>Shows a notification. RabbitMQ is not needed for this.</summary>
/// <param name="Notification">The notification.</param>
public sealed record NotifyRequest(NotificationMessage Notification) : LocalRequest;

/// <summary>Opens a window.</summary>
/// <param name="Window">The window.</param>
public sealed record OpenWindowRequest(WindowKind Window) : LocalRequest;

/// <summary>Turns "do not disturb" on or off.</summary>
/// <param name="IsOn">The wanted state.</param>
/// <param name="Minutes">How long it stays on, or <c>null</c> until it is turned off.</param>
public sealed record DoNotDisturbRequest(bool IsOn, int? Minutes = null) : LocalRequest;

/// <summary>Brings the character back to the main monitor.</summary>
public sealed record BringBackRequest : LocalRequest;

/// <summary>Ends the app. The installer uses this before an update.</summary>
public sealed record ExitRequest : LocalRequest;

/// <summary>The answer to a request.</summary>
/// <param name="Error">What went wrong, or <c>null</c> after a success.</param>
public sealed record LocalResponse(string? Error = null);

/// <summary>Carries out requests from other programs.</summary>
/// <param name="notifications">Shows notifications.</param>
/// <param name="doNotDisturb">The "do not disturb" service.</param>
/// <param name="shell">Opens windows.</param>
public sealed class LocalRequestHandler(
    INotificationCenter notifications,
    IDoNotDisturb doNotDisturb,
    IAppShell shell)
{
    /// <summary>Carries out a request. A new kind of request without an action does not compile.</summary>
    /// <param name="request">The request.</param>
    public LocalResponse Handle(LocalRequest request) => request switch
    {
        NotifyRequest(var notification) => Notify(notification),
        OpenWindowRequest(var window) => Open(window),
        DoNotDisturbRequest(var isOn, var minutes) => SetDoNotDisturb(isOn, minutes),
        BringBackRequest => Run(shell.BringBackCharacter),
        ExitRequest => Run(shell.Shutdown),
    };

    private static LocalResponse Run(Action action)
    {
        action();
        return new LocalResponse();
    }

    // As JSON, an enum can also be a number, and not every number is a window.
    private LocalResponse Open(WindowKind window) => Enum.IsDefined(window)
        ? Run(() => shell.Open(window))
        : new LocalResponse("There is no such window.");

    private LocalResponse Notify(NotificationMessage notification) => notification is { HasContent: true }
        ? Run(() => notifications.Post(AppMessages.FromOtherProgram(notification)))
        : new LocalResponse("The notification needs a title or a text.");

    private LocalResponse SetDoNotDisturb(bool isOn, int? minutes)
    {
        if (!isOn)
            return Run(doNotDisturb.TurnOff);

        return minutes is null or (>= 1 and <= DoNotDisturbViewModel.MaxMinutes)
            ? Run(() => doNotDisturb.TurnOn(minutes is { } value ? TimeSpan.FromMinutes(value) : null))
            : new LocalResponse($"The minutes must be between 1 and {DoNotDisturbViewModel.MaxMinutes}.");
    }
}
