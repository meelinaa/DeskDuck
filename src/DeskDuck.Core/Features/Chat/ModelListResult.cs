namespace DeskDuck.Core.Features.Chat;

/// <summary>The installed models, or the information that the service cannot be reached.</summary>
public union ModelListResult(InstalledModels, ServiceUnavailable);

/// <summary>The installed models.</summary>
/// <param name="Names">The names. The list can be empty.</param>
public sealed record InstalledModels(IReadOnlyList<string> Names);
