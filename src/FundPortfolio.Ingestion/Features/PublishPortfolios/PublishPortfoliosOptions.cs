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
    /// How many months the portfolio of an ETF stays on the screen after its own. The next one takes at most 15 days to
    /// arrive. An older one would contradict the page of the ETF, which shows the portfolio of the day.
    /// </summary>
    [Range(0, MaxMonths)]
    public int MaxEtfAgeInMonths { get; set; } = 2;

    /// <summary>
    /// The same for the other funds. Their managers may hide the portfolio for 180 days, and no other page shows it.
    /// </summary>
    [Range(0, MaxMonths)]
    public int MaxFundAgeInMonths { get; set; } = 8;
}
