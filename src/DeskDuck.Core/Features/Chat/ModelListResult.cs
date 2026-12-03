namespace DeskDuck.Core.Features.Chat;

/// <summary>The installed models, or why they cannot be listed.</summary>
public union ModelListResult(InstalledModels, ServiceUnavailable, UnencryptedConnection);

/// <summary>The installed models.</summary>
/// <param name="Names">The names. The list can be empty.</param>
public sealed record InstalledModels(IReadOnlyList<string> Names);
