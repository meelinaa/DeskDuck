namespace DeskDuck.Core.Features.DoNotDisturb;

/// <summary>Whether notifications are held back, and why.</summary>
public closed record class DoNotDisturbState;

/// <summary>Notifications are shown.</summary>
public sealed record DoNotDisturbOff : DoNotDisturbState;

/// <summary>The user turned it on.</summary>
/// <param name="Until">When it ends, or <c>null</c> when it stays on until it is turned off.</param>
public sealed record DoNotDisturbByUser(DateTimeOffset? Until) : DoNotDisturbState;

/// <summary>A focus phase is running.</summary>
public sealed record DoNotDisturbByFocus : DoNotDisturbState;

/// <summary>The daily quiet time is active.</summary>
/// <param name="Until">When it ends.</param>
public sealed record DoNotDisturbBySchedule(DateTimeOffset Until) : DoNotDisturbState;

/// <summary>A presentation, a game or another full-screen application is running.</summary>
public sealed record DoNotDisturbByFullScreen : DoNotDisturbState;
