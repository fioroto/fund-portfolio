using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Ingestion.Features.PublishPortfolios;

internal sealed class PublishPortfoliosOptions
{
    public const string Section = "PublishPortfolios";

    private const int MaxMonths = 1200;

    /// <summary>
    /// When more than this fraction of a portfolio cannot be seen, the API stays with the last month that could.
    /// </summary>
    [Range(0, 1)]
    public decimal MaxUnavailable { get; set; } = 0.20m;

    /// <summary>
    /// How many months the portfolio of an ETF stays on the screen after its own. Some managers hide each portfolio for 90
    /// days, so the next one opens about four months after it, and CVM takes up to a week to remake the file. With four
    /// months here, the ETF would leave the screen in between.
    /// </summary>
    [Range(0, MaxMonths)]
    public int MaxEtfAgeInMonths { get; set; } = 5;

    /// <summary>The same for the other funds, whose managers may hide the portfolio for 180 days.</summary>
    [Range(0, MaxMonths)]
    public int MaxFundAgeInMonths { get; set; } = 8;
}
