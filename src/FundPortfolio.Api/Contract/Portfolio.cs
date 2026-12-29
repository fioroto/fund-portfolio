using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Api.Contract;

/// <summary>
/// The portfolio of a fund at the end of a month. This type and the ones inside it are public because .NET only validates
/// requests of public types.
/// </summary>
public sealed record Portfolio : IValidatableObject
{
    /// <summary>Text without punctuation. Since July 2026 the first twelve positions may hold letters.</summary>
    public const string CnpjPattern = "^[0-9A-Z]{12}[0-9]{2}$";

    [MaxLength(250)]
    public required string FundName { get; init; }

    /// <summary>In reais, on the day of the portfolio.</summary>
    public required decimal NetAssetValue { get; init; }

    /// <summary>What the manager hides, from 0 to 100. It is not among the assets.</summary>
    public required decimal HiddenPercentage { get; init; }

    /// <summary>When it becomes visible.</summary>
    public DateOnly? HiddenUntil { get; init; }

    /// <summary>SHA-256 of the content. It tells who registers whether anything changed.</summary>
    [RegularExpression("^[0-9a-f]{64}$")]
    public required string ContentHash { get; init; }

    /// <summary>In the order of the screen.</summary>
    public required IReadOnlyList<Holding> Holdings { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Holdings.Any(holding => holding is null))
        {
            yield return new ValidationResult("A holding cannot be null.", [nameof(Holdings)]);
        }
    }
}
