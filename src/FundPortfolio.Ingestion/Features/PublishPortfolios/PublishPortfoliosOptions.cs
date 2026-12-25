using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Ingestion.Features.PublishPortfolios;

internal sealed class PublishPortfoliosOptions
{
    public const string Section = "PublishPortfolios";

    /// <summary>
    /// When more than this fraction of a portfolio cannot be seen, the API stays with the last month that could.
    /// </summary>
    [Range(0, 1)]
    public decimal MaxUnavailable { get; set; } = 0.20m;
}
