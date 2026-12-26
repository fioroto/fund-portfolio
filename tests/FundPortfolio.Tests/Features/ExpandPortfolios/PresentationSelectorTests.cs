using FundPortfolio.Ingestion.Features.ExpandPortfolios;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.ExpandPortfolios;

public sealed class PresentationSelectorTests
{
    private static readonly AssetKey FloatingRateBond = AssetKey.Bond("210100", new DateOnly(2028, 9, 1));
    private static readonly AssetKey InflationBond = AssetKey.Bond("760199", new DateOnly(2035, 5, 15));
    private static readonly AssetKey ForeignEtf = AssetKey.Foreign("IVV");
    private static readonly AssetKey DollarFuture = AssetKey.Create("FUTURE", "DOLF27");

    [Theory]
    [InlineData(80, true, nameof(Presentation.Futures))]
    [InlineData(79.9, true, nameof(Presentation.Holdings))]
    [InlineData(100, false, nameof(Presentation.Holdings))]
    public void Futures_explain_the_fund_whose_money_only_guarantees_them(double guarantee, bool hasFutures, string expected)
    {
        var portfolio = new List<LookThroughHolding>
        {
            Asset(FloatingRateBond, ((decimal)guarantee / 2) + 1),
            Asset(AssetKey.Repo, (decimal)guarantee / 2),
            Asset(AssetKey.NetCash, -1),
            Asset(ForeignEtf, 100 - (decimal)guarantee),
        };
        if (hasFutures)
        {
            portfolio.Add(new LookThroughHolding(DollarFuture.ToShort(), HoldingKind.Derivative, 5, 0, null));
        }

        Assert.Equal(expected, Select(portfolio).ToString());
    }

    [Fact]
    public void A_bond_that_the_fund_buys_for_its_return_is_not_a_guarantee() => Assert.Equal(
        Presentation.SingleAsset,
        Select([Asset(InflationBond, 100), new LookThroughHolding(DollarFuture, HoldingKind.Derivative, 5, 0, null)]));

    [Theory]
    [InlineData(90, nameof(Presentation.SingleAsset))]
    [InlineData(89.9, nameof(Presentation.Holdings))]
    public void One_asset_explains_the_fund_that_puts_almost_everything_in_it(double weight, string expected) =>
        Assert.Equal(expected, Select([Asset(ForeignEtf, (decimal)weight), Asset(AssetKey.NetCash, 100 - (decimal)weight)]).ToString());

    private static Presentation Select(IReadOnlyCollection<LookThroughHolding> holdings) =>
        PresentationSelector.Select(holdings, new ExpandPortfoliosOptions());

    private static LookThroughHolding Asset(AssetKey asset, decimal weight) =>
        new(asset, weight < 0 ? HoldingKind.Liability : HoldingKind.Asset, null, weight * 10, weight);
}
