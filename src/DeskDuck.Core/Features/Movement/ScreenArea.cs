namespace DeskDuck.Core.Features.Movement;

/// <summary>
/// The part of the desktop the duck may walk on, in physical screen pixels.
/// The origin matters: on a secondary monitor it is not (0, 0) and can be negative.
/// </summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct ScreenArea(int X, int Y, int Width, int Height);
