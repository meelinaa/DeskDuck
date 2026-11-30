namespace DeskDuck.Cli;

/// <summary>
/// The exit codes, so scripts can react to them. 1 is used by the parser for a wrong call.
/// </summary>
internal static class ExitCode
{
    /// <summary>The request was carried out.</summary>
    internal const int Success = 0;

    /// <summary>The call was right, but the request could not be carried out.</summary>
    internal const int NotDelivered = 2;
}
