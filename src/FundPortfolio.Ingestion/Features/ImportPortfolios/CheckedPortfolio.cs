using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>A portfolio ready to be stored. The percentages go from 0 to 100.</summary>
/// <param name="Fund">Whose portfolio it is.</param>
/// <param name="ReferenceDate">The last day of the month.</param>
/// <param name="HiddenPercentage">Net share that the manager hides.</param>
/// <param name="GrossHiddenPercentage">The same without netting assets against liabilities.</param>
/// <param name="HiddenUntil">When everything hidden becomes visible.</param>
/// <param name="UndetailedPercentage">What is missing for the sum to reach 100.</param>
/// <param name="RejectionReason">Why the portfolio cannot be published, or null.</param>
/// <param name="Holdings">In the order of the screen. Empty when the portfolio is rejected.</param>
internal sealed record CheckedPortfolio(
    CdaFund Fund,
    DateOnly ReferenceDate,
    decimal HiddenPercentage,
    decimal GrossHiddenPercentage,
    DateOnly? HiddenUntil,
    decimal UndetailedPercentage,
    string? RejectionReason,
    IReadOnlyList<Holding> Holdings)
{
    /// <summary>Changes only when something that would be stored changes.</summary>
    public string ComputeContentHash()
    {
        var hash = new ContentHash().AddLine(
            Fund.Name, Fund.IsEtf, Fund.NetAssetValue, HiddenPercentage, GrossHiddenPercentage, HiddenUntil, UndetailedPercentage, RejectionReason);
        foreach (var holding in Holdings)
        {
            hash.AddLine(holding.AssetKey, holding.Kind, holding.Quantity, holding.MarketValue, holding.Weight);
        }

        return hash.ToString();
    }
}
