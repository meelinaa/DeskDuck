using System.ComponentModel.DataAnnotations;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>How notifications are shown. Bound to the "Notifications" section.</summary>
public sealed record NotificationOptions : IValidatableObject
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Notifications";

    /// <summary>The shortest allowed display time.</summary>
    public const int MinDisplaySeconds = 3;

    /// <summary>The longest allowed display time.</summary>
    public const int MaxDisplaySeconds = 600;

    /// <summary>How long a notification stays visible, unless it is closed.</summary>
    [Range(MinDisplaySeconds, MaxDisplaySeconds)]
    public int DisplaySeconds { get; set; } = 30;

    /// <summary>
    /// Rules for single senders. The configuration can contain null even where the type does not
    /// allow it.
    /// </summary>
    public IReadOnlyList<SenderRule> Rules { get; set => field = value ?? []; } = [];

    /// <summary>Returns the rule for a sender, or <c>null</c>.</summary>
    /// <param name="source">The sender.</param>
    public SenderRule? FindRule(string? source) => string.IsNullOrWhiteSpace(source)
        ? null
        : Rules.FirstOrDefault(
            rule => string.Equals(rule.Source?.Trim(), source.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Compares the content of the rules. Records only compare the list reference.</summary>
    /// <param name="other">The other options.</param>
    public bool Equals(NotificationOptions? other) =>
        other is not null && DisplaySeconds == other.DisplaySeconds && Rules.SequenceEqual(other.Rules);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(DisplaySeconds, Rules.Count);

    /// <inheritdoc/>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Rules.Any(rule => rule.DisplaySeconds is < MinDisplaySeconds or > MaxDisplaySeconds))
        {
            yield return new ValidationResult(
                $"The display time of a rule must be between {MinDisplaySeconds} and {MaxDisplaySeconds} seconds.",
                [nameof(Rules)]);
        }
    }
}
