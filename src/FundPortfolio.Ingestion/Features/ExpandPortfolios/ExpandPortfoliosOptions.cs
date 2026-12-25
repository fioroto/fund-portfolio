using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

internal sealed class ExpandPortfoliosOptions
{
    public const string Section = "ExpandPortfolios";

    /// <summary>A fund that hides more than this, as a fraction of its assets, stays as a quota.</summary>
    [Range(0, 1)]
    public decimal MaxHidden { get; set; } = 0.20m;

    /// <summary>
    /// How many funds inside funds are opened in a row. Far above what exists, it only stops funds that invest in
    /// each other.
    /// </summary>
    [Range(1, 100)]
    public int MaxDepth { get; set; } = 20;
}
