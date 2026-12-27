using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

internal sealed class ExpandPortfoliosOptions
{
    public const string Section = "ExpandPortfolios";

    /// <summary>A fund that hides more than this, as a fraction of its assets, stays as a quota.</summary>
    [Range(0, 1)]
    public decimal MaxHidden { get; set; } = 0.20m;

    /// <summary>
    /// An ETF with futures and at least this fraction in floating rate bonds and repos follows part of its index with the
    /// futures: the money is there to guarantee them. Below are the ETFs that only invest their spare cash, up to 4 %.
    /// </summary>
    [Range(0, 1)]
    public decimal MinEtfGuarantee { get; set; } = 0.15m;

    /// <summary>The same for the other funds, which also buy these bonds for their return.</summary>
    [Range(0, 1)]
    public decimal MinFundGuarantee { get; set; } = 0.80m;

    /// <summary>With at least this fraction in one asset, the fund is explained by it.</summary>
    [Range(0, 1)]
    public decimal MinSingleAsset { get; set; } = 0.90m;

    /// <summary>With more than this fraction in assets that the file does not identify, nothing explains the fund.</summary>
    [Range(0, 1)]
    public decimal MaxUnidentified { get; set; } = 0.20m;

    /// <summary>
    /// How many funds inside funds are opened in a row. Far above what exists, it only stops funds that invest in
    /// each other.
    /// </summary>
    [Range(1, 100)]
    public int MaxDepth { get; set; } = 20;
}
