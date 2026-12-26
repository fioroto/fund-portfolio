using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

/// <summary>
/// Tells the funds that a list of assets explains from those that it does not. An ETF that follows gold through
/// futures only has treasury bonds and repos, and its list says nothing about gold. One that follows bitcoin with
/// coins and futures seems to have 40 % in treasury bonds.
/// </summary>
internal static class PresentationSelector
{
    /// <summary>The bond that pays the interest rate of each day: LFT, or Tesouro Selic.</summary>
    private static readonly string FloatingRateBond = AssetKey.Bond("210100", maturityDate: null).Value;

    public static Presentation Select(IReadOnlyCollection<LookThroughHolding> holdings, bool isEtf, ExpandPortfoliosOptions options)
    {
        var guarantee = holdings.Where(holding => IsGuarantee(holding.AssetKey)).Sum(holding => holding.Weight ?? 0);
        var minGuarantee = isEtf ? options.MinEtfGuarantee : options.MinFundGuarantee;
        if (guarantee >= minGuarantee * 100 && holdings.Any(holding => holding.AssetKey.IsFuture))
        {
            return Presentation.Futures;
        }

        return holdings.Any(holding => holding.Weight >= options.MinSingleAsset * 100) ? Presentation.SingleAsset : Presentation.Holdings;
    }

    private static bool IsGuarantee(AssetKey asset) =>
        asset == AssetKey.Repo || asset.Value.StartsWith(FloatingRateBond, StringComparison.Ordinal);
}
