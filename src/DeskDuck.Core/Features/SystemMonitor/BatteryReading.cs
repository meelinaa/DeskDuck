namespace DeskDuck.Core.Features.SystemMonitor;

/// <summary>The state of the battery at one point in time.</summary>
/// <param name="Percent">The charge level from 0 to 100.</param>
/// <param name="IsCharging">Whether the battery is currently charging.</param>
public readonly record struct BatteryReading(double Percent, bool IsCharging);
