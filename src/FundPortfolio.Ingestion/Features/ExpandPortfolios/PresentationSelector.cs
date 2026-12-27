using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

/// <summary>
/// Tells the funds that a list of assets explains from those that it does not. An ETF that follows gold through
/// futures only has treasury bonds and repos, and its list says nothing about gold. One that follows bitcoin with
/// coins and futures seems to have 40 % in treasury bonds. And some managers send a list without the names.
/// </summary>
internal static class PresentationSelector
{
    /// <summary>The bond that pays the interest rate of each day: LFT, or Tesouro Selic.</summary>
    private static readonly string FloatingRateBond = AssetKey.Bond("210100", maturityDate: null).Value;

    /// <param name="portfolio">The portfolio as the manager declared it.</param>
    /// <param name="holdings">What is in it once the funds inside it are opened.</param>
    /// <param name="unidentifiedAssets">Assets without a name, in any portfolio.</param>
    /// <param name="options">The limits.</param>
    public static Presentation Select(
        StoredPortfolio portfolio, IReadOnlyCollection<LookThroughHolding> holdings, IReadOnlySet<AssetKey> unidentifiedAssets, ExpandPortfoliosOptions options)
    {
        if (SumWeights(holdings, unidentifiedAssets.Contains) > options.MaxUnidentified * 100)
        {
            return Presentation.Unidentified;
        }

        var minGuarantee = portfolio.IsEtf ? options.MinEtfGuarantee : options.MinFundGuarantee;
        if (SumWeights(holdings, IsGuarantee) >= minGuarantee * 100 && UsesFutures(portfolio, holdings))
        {
            return Presentation.Futures;
        }

        return holdings.Any(holding => holding.Weight >= options.MinSingleAsset * 100) ? Presentation.SingleAsset : Presentation.Holdings;
    }

    private static decimal SumWeights(IEnumerable<LookThroughHolding> holdings, Func<AssetKey, bool> isIncluded) =>
        holdings.Where(holding => isIncluded(holding.AssetKey)).Sum(holding => holding.Weight ?? 0);

    /// <summary>
    /// An ETF follows its index with futures of its own. The fund where it leaves its spare cash may have others, and
    /// they say nothing about the ETF. The other funds often keep everything in a master.
    /// </summary>
    private static bool UsesFutures(StoredPortfolio portfolio, IEnumerable<LookThroughHolding> holdings) =>
        portfolio.IsEtf ? portfolio.Holdings.Any(holding => holding.IsOpenFuture) : holdings.Any(holding => holding.AssetKey.IsFuture);

    private static bool IsGuarantee(AssetKey asset) =>
        asset == AssetKey.Repo || asset.Value.StartsWith(FloatingRateBond, StringComparison.Ordinal);
}
