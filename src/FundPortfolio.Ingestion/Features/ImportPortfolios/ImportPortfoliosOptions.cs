using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>Limits of the checks, as fractions: 0.05 is 5 %.</summary>
internal sealed class ImportPortfoliosOptions
{
    public const string Section = "ImportPortfolios";

    /// <summary>A portfolio whose weights miss 100 % by more than this is not published.</summary>
    [Range(0, 1)]
    public decimal MaxUndetailed { get; set; } = 0.05m;

    /// <summary>
    /// A portfolio with more than this of its net asset value in shares at prices that are not the ones of the month
    /// is not published: the manager delivered the portfolio of another month.
    /// </summary>
    [Range(0, 1)]
    public decimal MaxMispriced { get; set; } = 0.5m;

    /// <summary>A quantity is dropped when its price is further than this from the price of the other funds.</summary>
    [Range(0, 1)]
    public decimal MaxPriceDifference { get; set; } = 0.005m;

    /// <summary>Reads every stored file again, even those already imported. Set by the <c>reprocess</c> command.</summary>
    public bool RereadAll { get; set; }
}
