using FundPortfolio.Ingestion.Features.ExpandPortfolios;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.ExpandPortfolios;

public sealed class LookThroughExpanderTests
{
    private static readonly Cnpj Fund = Cnpj.Parse("13143665000104");
    private static readonly Cnpj Master = Cnpj.Parse("20485420000112");
    private static readonly Cnpj CashFund = Cnpj.Parse("09215250000113");
    private static readonly Cnpj Etf = Cnpj.Parse("10406511000161");

    private static readonly AssetKey Petrobras = AssetKey.Equity("PETR4");
    private static readonly AssetKey Vale = AssetKey.Equity("VALE3");
    private static readonly AssetKey GoldFuture = AssetKey.Create("FUTURE", "GLDZ26");

    private readonly Dictionary<Cnpj, StoredPortfolio> _portfolios = [];
    private readonly HashSet<Cnpj> _lateFunds = [];
    private readonly HashSet<AssetKey> _unidentifiedAssets = [];
    private readonly ExpandPortfoliosOptions _options = new();

    [Fact]
    public void The_weight_multiplies()
    {
        Add(Fund, 1_000, Quota(Master, 600), Asset(AssetKey.Cash, 400));
        Add(Master, 50_000, Asset(Petrobras, 5_000), Asset(Vale, 45_000));

        var portfolio = Expand();

        Assert.Equal([(Vale, 54m, 540m), (AssetKey.NetCash, 40m, 400m), (Petrobras, 6m, 60m)], Lines(portfolio));
        Assert.Equal((0m, 0m, 0m), (portfolio.HiddenPercentage, portfolio.UndetailedPercentage, portfolio.UnavailablePercentage));
    }

    [Fact]
    public void Opens_until_the_last_level()
    {
        Add(Fund, 1_000, Quota(Master, 1_000));
        Add(Master, 1_000, Quota(CashFund, 500), Asset(Petrobras, 500));
        Add(CashFund, 8_000, Asset(AssetKey.Repo, 8_000));

        Assert.Equal([(Petrobras, 50m, 500m), (AssetKey.Repo, 50m, 500m)], Lines(Expand()));
    }

    [Fact]
    public void The_same_asset_reached_by_two_paths_is_one_line()
    {
        Add(Fund, 1_000, Quota(Master, 500), Quota(CashFund, 300), Asset(Petrobras, 200, quantity: 5));
        Add(Master, 1_000, Asset(Petrobras, 900, quantity: 20), Quota(CashFund, 100));
        Add(CashFund, 1_000, Asset(AssetKey.Repo, 1_000));

        var portfolio = Expand();

        Assert.Equal([(Petrobras, 65m, 650m), (AssetKey.Repo, 35m, 350m)], Lines(portfolio));
        Assert.Null(portfolio.Holdings[0].Quantity);
    }

    [Fact]
    public void What_is_outside_the_funds_keeps_its_quantity()
    {
        Add(Fund, 1_000, Asset(Petrobras, 1_000, quantity: 25));

        Assert.Equal(25, Expand().Holdings.Single().Quantity);
    }

    [Fact]
    public void An_etf_stays_as_a_quota()
    {
        Add(Fund, 1_000, Quota(Etf, 1_000));
        Add(Etf, 5_000, isEtf: true, holdings: Asset(Petrobras, 5_000));

        Assert.Equal([(AssetKey.Fund(Etf), 100m, 1_000m)], Lines(Expand()));
    }

    [Fact]
    public void A_fund_without_a_good_portfolio_stays_as_a_quota()
    {
        Add(Fund, 1_000, Quota(Master, 1_000));

        var portfolio = Expand();

        Assert.Equal([(AssetKey.Fund(Master), 100m, 1_000m)], Lines(portfolio));
        Assert.Equal(0, portfolio.UnavailablePercentage);
    }

    [Fact]
    public void A_late_fund_makes_the_portfolio_wait()
    {
        Add(Fund, 1_000, Quota(Master, 700), Asset(Vale, 300));
        _lateFunds.Add(Master);

        var portfolio = Expand();

        Assert.Equal([(AssetKey.Fund(Master), 70m, 700m), (Vale, 30m, 300m)], Lines(portfolio));
        Assert.Equal((70m, null), (portfolio.UnavailablePercentage, portfolio.HiddenUntil));
    }

    [Fact]
    public void What_the_fund_inside_hides_is_hidden_here_too()
    {
        Add(Fund, 1_000, Quota(Master, 500), Asset(Vale, 500));
        Add(Master, 2_000, Asset(Petrobras, 1_800));
        Hide(Master, net: 10, gross: 14, new DateOnly(2027, 2, 28));

        var portfolio = Expand();

        Assert.Equal([(Vale, 50m, 500m), (Petrobras, 45m, 450m)], Lines(portfolio));
        Assert.Equal((5m, 7m, new DateOnly(2027, 2, 28)), (portfolio.HiddenPercentage, portfolio.UnavailablePercentage, portfolio.HiddenUntil));
        Assert.Equal(0, portfolio.UndetailedPercentage);
    }

    [Fact]
    public void A_fund_that_hides_too_much_stays_as_a_quota_but_its_hidden_part_counts()
    {
        Add(Fund, 1_000, Quota(Master, 1_000));
        Add(Master, 2_000, Asset(Petrobras, 1_580));
        Hide(Master, net: 21, gross: 21, new DateOnly(2027, 2, 28));

        var portfolio = Expand();

        Assert.Equal([(AssetKey.Fund(Master), 100m, 1_000m)], Lines(portfolio));
        Assert.Equal((0m, 21m, new DateOnly(2027, 2, 28)), (portfolio.HiddenPercentage, portfolio.UnavailablePercentage, portfolio.HiddenUntil));
    }

    [Fact]
    public void Liabilities_subtract_and_derivatives_stay_out_of_the_sum()
    {
        var shortVale = Vale.ToShort();
        Add(Fund, 1_000, Quota(Master, 500), Asset(AssetKey.Repo, 500));
        Add(Master, 1_000, Asset(Petrobras, 1_200), Line(shortVale, HoldingKind.Liability, -200), Line(GoldFuture, HoldingKind.Derivative, 4_000));

        var portfolio = Expand();

        Assert.Equal(
            [
                new LookThroughHolding(Petrobras, HoldingKind.Asset, null, 600, 60),
                new LookThroughHolding(AssetKey.Repo, HoldingKind.Asset, null, 500, 50),
                new LookThroughHolding(shortVale, HoldingKind.Liability, null, -100, -10),
                new LookThroughHolding(GoldFuture, HoldingKind.Derivative, null, 2_000, null),
            ],
            portfolio.Holdings);
        Assert.Equal(0, portfolio.UndetailedPercentage);
    }

    [Fact]
    public void What_is_to_be_received_and_paid_is_one_line_of_cash()
    {
        // SMAL11 in October 2026: it sold a third of the portfolio, bought another, and neither was settled yet.
        Add(
            Fund,
            10_000,
            Asset(Vale, 9_928),
            Asset(AssetKey.Receivable, 2_916),
            Line(AssetKey.Payable, HoldingKind.Liability, -2_869),
            Asset(AssetKey.Cash, 26),
            Line(AssetKey.OtherLiability, HoldingKind.Liability, -1));

        var portfolio = Expand();

        Assert.Equal([(Vale, 99.28m, 9_928m), (AssetKey.NetCash, 0.72m, 72m)], Lines(portfolio));
        Assert.Equal(0, portfolio.UndetailedPercentage);
    }

    [Fact]
    public void Cash_that_is_missing_is_a_liability()
    {
        Add(Fund, 1_000, Asset(Vale, 1_120), Line(AssetKey.Payable, HoldingKind.Liability, -120));

        Assert.Equal(new LookThroughHolding(AssetKey.NetCash, HoldingKind.Liability, null, -120, -12), Expand().Holdings[^1]);
    }

    [Fact]
    public void The_adjustment_of_a_future_is_cash_and_the_future_has_no_weight()
    {
        // OURO11 follows gold with 4,472 contracts, and the file only has the 0.16 % that it lost on the last day.
        Add(
            Fund,
            10_000,
            Asset(AssetKey.Repo, 10_016),
            Line(GoldFuture, HoldingKind.Liability, -16, quantity: 4_472),
            Asset(AssetKey.Create("FUTURE", "GLDX26"), 5));

        Assert.Equal(
            [
                new LookThroughHolding(AssetKey.Repo, HoldingKind.Asset, null, 10_016, 100.16m),
                new LookThroughHolding(AssetKey.NetCash, HoldingKind.Liability, null, -11, -0.11m),
                new LookThroughHolding(GoldFuture, HoldingKind.Derivative, 4_472, 0, null),
            ],
            Expand().Holdings);
    }

    [Fact]
    public void The_futures_of_the_funds_inside_have_no_quantity()
    {
        Add(Fund, 1_000, Quota(Master, 500), Asset(AssetKey.Repo, 500), Asset(GoldFuture, 0, quantity: 10));
        Add(Master, 1_000, Asset(AssetKey.Repo, 990), Asset(GoldFuture, 10, quantity: 7));

        Assert.Equal(new LookThroughHolding(GoldFuture, HoldingKind.Derivative, null, 0, null), Expand().Holdings[^1]);
    }

    [Fact]
    public void Says_what_explains_the_fund()
    {
        Add(Fund, 1_000, Asset(AssetKey.Repo, 1_000), Line(GoldFuture, HoldingKind.Derivative, 990, quantity: 3));

        Assert.Equal(Presentation.Futures, Expand().Presentation);
    }

    [Fact]
    public void Funds_that_invest_in_each_other_end_with_what_they_hold()
    {
        // Half of the 10 % that goes to the other fund comes back, and so on: 90 / 0.95 = 94.7368 % in the end.
        Add(Fund, 1_000, Quota(Master, 100), Asset(Vale, 900));
        Add(Master, 1_000, Quota(Fund, 500), Asset(Petrobras, 500));

        var portfolio = Expand();

        Assert.Equal([(Vale, 94.736842m, 947.37m), (Petrobras, 5.263158m, 52.63m)], Lines(portfolio));
        Assert.False(portfolio.ReachedMaxDepth);
    }

    [Fact]
    public void Stops_at_the_last_level_allowed_and_says_so()
    {
        _options.MaxDepth = 1;
        Add(Fund, 1_000, Quota(Master, 1_000));
        Add(Master, 1_000, Quota(CashFund, 1_000));
        Add(CashFund, 1_000, Asset(AssetKey.Repo, 1_000));

        var portfolio = Expand();

        Assert.Equal([(AssetKey.Fund(CashFund), 100m, 1_000m)], Lines(portfolio));
        Assert.True(portfolio.ReachedMaxDepth);
    }

    [Fact]
    public void An_unidentified_asset_counts_wherever_it_is()
    {
        Add(Fund, 1_000, Quota(Master, 500), Asset(Vale, 500));
        Add(Master, 1_000, Asset(Petrobras, 1_000));
        Assert.Equal(Presentation.Holdings, Expand().Presentation);

        _unidentifiedAssets.Add(Petrobras);

        Assert.Equal(Presentation.Unidentified, Expand().Presentation);
    }

    [Fact]
    public void The_hash_changes_only_with_the_content()
    {
        Add(Fund, 1_000, Quota(Master, 1_000));
        Add(Master, 1_000, Asset(Petrobras, 1_000));
        var hash = Expand().ComputeContentHash();
        Assert.Equal(hash, Expand().ComputeContentHash());

        Add(Master, 1_000, Asset(Petrobras, 999), Asset(Vale, 1));
        Assert.NotEqual(hash, Expand().ComputeContentHash());
    }

    private LookThroughPortfolio Expand() => LookThroughExpander.Expand(Fund, new StoredMonth(_portfolios, _lateFunds, _unidentifiedAssets), _options);

    private static IEnumerable<(AssetKey AssetKey, decimal? Weight, decimal MarketValue)> Lines(LookThroughPortfolio portfolio) =>
        portfolio.Holdings.Select(holding => (holding.AssetKey, holding.Weight, holding.MarketValue));

    private void Add(Cnpj fund, decimal netAssetValue, params StoredHolding[] holdings) => Add(fund, netAssetValue, isEtf: false, holdings);

    private void Add(Cnpj fund, decimal netAssetValue, bool isEtf, params StoredHolding[] holdings) =>
        _portfolios[fund] = new StoredPortfolio(1, fund, isEtf, IsListed: true, netAssetValue, 0, 0, HiddenUntil: null) { Holdings = holdings };

    private void Hide(Cnpj fund, decimal net, decimal gross, DateOnly until) =>
        _portfolios[fund] = _portfolios[fund] with { HiddenPercentage = net, GrossHiddenPercentage = gross, HiddenUntil = until };

    private static StoredHolding Quota(Cnpj fund, decimal marketValue) => Asset(AssetKey.Fund(fund), marketValue);

    private static StoredHolding Asset(AssetKey assetKey, decimal marketValue, decimal? quantity = null) =>
        Line(assetKey, HoldingKind.Asset, marketValue, quantity);

    private static StoredHolding Line(AssetKey assetKey, HoldingKind kind, decimal marketValue, decimal? quantity = null) =>
        new(1, assetKey, kind, quantity, marketValue);
}
