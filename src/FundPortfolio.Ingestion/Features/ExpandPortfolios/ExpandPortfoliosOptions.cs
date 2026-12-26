using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

internal sealed class ExpandPortfoliosOptions
{
    public const string Section = "ExpandPortfolios";

    /// <summary>A fund that hides more than this, as a fraction of its assets, stays as a quota.</summary>
    [Range(0, 1)]
    public decimal MaxHidden { get; set; } = 0.20m;

    /// <summary>
    /// With futures, and at least this fraction in treasury bonds, repos and cash, the fund is explained by the futures.
    /// </summary>
    [Range(0, 1)]
    public decimal MinGuarantee { get; set; } = 0.80m;

    /// <summary>With at least this fraction in one asset, the fund is explained by it.</summary>
    [Range(0, 1)]
    public decimal MinSingleAsset { get; set; } = 0.90m;

    /// <summary>
    /// How many funds inside funds are opened in a row. Far above what exists, it only stops funds that invest in
    /// each other.
    /// </summary>
    [Range(1, 100)]
    public int MaxDepth { get; set; } = 20;
}
