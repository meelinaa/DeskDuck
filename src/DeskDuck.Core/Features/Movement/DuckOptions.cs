using System.ComponentModel.DataAnnotations;

namespace DeskDuck.Core.Features.Movement;

/// <summary>
/// Controls how the duck moves. Bound to the "Duck" section; changes apply immediately.
/// </summary>
public sealed record DuckOptions : IValidatableObject
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Duck";

    /// <summary>The lowest allowed <see cref="Speed"/>.</summary>
    public const double MinSpeed = 0.1;

    /// <summary>The highest allowed <see cref="Speed"/>.</summary>
    public const double MaxSpeed = 50;

    /// <summary>The longest allowed wait in seconds.</summary>
    public const int MaxWaitLimitSeconds = 3600;

    /// <summary>Pixels per movement tick at 100 % display scaling (about 60 ticks per second).</summary>
    [Range(MinSpeed, MaxSpeed)]
    public double Speed { get; set; } = 2.0;

    /// <summary>The shortest wait at a destination, in seconds.</summary>
    [Range(0, MaxWaitLimitSeconds)]
    public int MinWaitSeconds { get; set; } = 5;

    /// <summary>The longest wait at a destination, in seconds.</summary>
    [Range(0, MaxWaitLimitSeconds)]
    public int MaxWaitSeconds { get; set; } = 15;

    /// <inheritdoc/>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MinWaitSeconds > MaxWaitSeconds)
        {
            yield return new ValidationResult(
                $"{nameof(MinWaitSeconds)} must not be greater than {nameof(MaxWaitSeconds)}.",
                [nameof(MinWaitSeconds), nameof(MaxWaitSeconds)]);
        }
    }
}
