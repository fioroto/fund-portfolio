using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Api.Contract;

/// <summary>
/// The portfolio of a fund in a month when it is released, or why it is not. Who registers it decides which. This type and
/// the ones inside it are public because .NET only validates requests of public types.
/// </summary>
public sealed record Portfolio : IValidatableObject
{
    /// <summary>Text without punctuation. Since July 2026 the first twelve positions may hold letters.</summary>
    public const string CnpjPattern = "^[0-9A-Z]{12}[0-9]{2}$";

    [MaxLength(250)]
    public required string FundName { get; init; }

    /// <summary>Whether the screen may show it.</summary>
    public required bool IsReleased { get; init; }

    public BlockReason? BlockReason { get; init; }

    [MaxLength(250)]
    public string? BlockDetail { get; init; }

    /// <summary>In reais, on the day of the portfolio.</summary>
    public decimal? NetAssetValue { get; init; }

    /// <summary>What the manager hides, from 0 to 100.</summary>
    public decimal? HiddenPercentage { get; init; }

    /// <summary>What is missing for the sum to reach 100.</summary>
    public decimal? UndetailedPercentage { get; init; }

    /// <summary>When what is hidden becomes visible.</summary>
    public DateOnly? HiddenUntil { get; init; }

    public Presentation? Presentation { get; init; }

    /// <summary>The last day on the screen.</summary>
    public DateOnly? DisplayUntil { get; init; }

    /// <summary>The file that it came from.</summary>
    [MaxLength(100)]
    public required string SourceFile { get; init; }

    [MaxLength(20)]
    public required string ScriptVersion { get; init; }

    /// <summary>SHA-256 of the content. It tells who registers whether anything changed.</summary>
    [RegularExpression("^[0-9a-f]{64}$")]
    public required string ContentHash { get; init; }

    /// <summary>In the order of the screen.</summary>
    public IReadOnlyList<Holding> Holdings { get; init; } = [];

    /// <summary>A portfolio is either complete or explained. The table has the same constraint.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (IsReleased
            && (BlockReason is not null || NetAssetValue is null || HiddenPercentage is null || UndetailedPercentage is null
                || Presentation is null || DisplayUntil is null))
        {
            yield return new ValidationResult(
                "A released portfolio has every figure, how to present it and until when, and no reason to be blocked.", [nameof(IsReleased)]);
        }

        if (!IsReleased && (BlockReason is null || Holdings.Count > 0))
        {
            yield return new ValidationResult("A blocked portfolio has a reason and no assets.", [nameof(IsReleased)]);
        }

        if (Holdings.Any(holding => holding is null))
        {
            yield return new ValidationResult("A holding cannot be null.", [nameof(Holdings)]);
        }
    }
}
