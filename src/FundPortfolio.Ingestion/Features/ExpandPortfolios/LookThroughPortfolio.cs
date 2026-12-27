using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

/// <summary>A portfolio with the funds inside it opened. The percentages go from 0 to 100.</summary>
/// <param name="PortfolioId">The portfolio as the manager declared it.</param>
/// <param name="HiddenPercentage">Net share hidden here and in the funds that were opened.</param>
/// <param name="HiddenUntil">When everything hidden becomes visible.</param>
/// <param name="UndetailedPercentage">What is missing for the sum to reach 100.</param>
/// <param name="UnavailablePercentage">
/// What the investor cannot see this month: hidden here or in any fund inside, or in a fund that is late.
/// </param>
/// <param name="Presentation">What explains the fund to the investor.</param>
/// <param name="ReachedMaxDepth">Whether a fund that could be opened stayed as a quota because it was too deep.</param>
/// <param name="Holdings">In the order of the screen.</param>
internal sealed record LookThroughPortfolio(
    int PortfolioId,
    decimal HiddenPercentage,
    DateOnly? HiddenUntil,
    decimal UndetailedPercentage,
    decimal UnavailablePercentage,
    Presentation Presentation,
    bool ReachedMaxDepth,
    IReadOnlyList<LookThroughHolding> Holdings)
{
    /// <summary>Changes only when something that would be stored changes.</summary>
    public string ComputeContentHash()
    {
        var hash = new ContentHash().AddLine(HiddenPercentage, HiddenUntil, UndetailedPercentage, UnavailablePercentage, Presentation);
        foreach (var holding in Holdings)
        {
            hash.AddLine(holding.AssetKey, holding.Kind, holding.Quantity, holding.MarketValue, holding.Weight);
        }

        return hash.ToString();
    }
}
