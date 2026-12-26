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
    [InlineData(true, 100, nameof(Presentation.Futures))]
    [InlineData(true, 15, nameof(Presentation.Futures))]
    [InlineData(true, 14.9, nameof(Presentation.Holdings))]
    [InlineData(false, 80, nameof(Presentation.Futures))]
    [InlineData(false, 79.9, nameof(Presentation.Holdings))]
    public void Futures_explain_the_fund_that_keeps_money_to_guarantee_them(bool isEtf, double guarantee, string expected)
    {
        var bondsAndRepos = GuaranteeOf((decimal)guarantee);

        Assert.Equal(expected, Select([.. bondsAndRepos, Open(DollarFuture.ToShort())], isEtf).ToString());
        Assert.Equal(Presentation.Holdings, Select(bondsAndRepos, isEtf));
    }

    [Fact]
    public void A_bond_that_the_fund_buys_for_its_return_is_not_a_guarantee() =>
        Assert.Equal(Presentation.SingleAsset, Select([Asset(InflationBond, 100), Open(DollarFuture)]));

    [Fact]
    public void What_the_fund_has_to_receive_for_shares_that_it_sold_is_not_a_guarantee() =>
        Assert.Equal(Presentation.Holdings, Select([Asset(ForeignEtf, 65), Asset(AssetKey.NetCash, 35), Open(DollarFuture)]));

    [Theory]
    [InlineData(90, nameof(Presentation.SingleAsset))]
    [InlineData(89.9, nameof(Presentation.Holdings))]
    public void One_asset_explains_the_fund_that_puts_almost_everything_in_it(double weight, string expected) =>
        Assert.Equal(expected, Select([Asset(ForeignEtf, (decimal)weight), Asset(AssetKey.NetCash, 100 - (decimal)weight)]).ToString());

    private static Presentation Select(IReadOnlyCollection<LookThroughHolding> holdings, bool isEtf = true) =>
        PresentationSelector.Select(holdings, isEtf, new ExpandPortfoliosOptions());

    private static IReadOnlyCollection<LookThroughHolding> GuaranteeOf(decimal weight) =>
        [Asset(FloatingRateBond, weight / 2), Asset(AssetKey.Repo, weight / 2), Asset(ForeignEtf, 100 - weight)];

    private static LookThroughHolding Open(AssetKey future) => new(future, HoldingKind.Derivative, 5, 0, null);

    private static LookThroughHolding Asset(AssetKey asset, decimal weight) =>
        new(asset, weight < 0 ? HoldingKind.Liability : HoldingKind.Asset, null, weight * 10, weight);
}
