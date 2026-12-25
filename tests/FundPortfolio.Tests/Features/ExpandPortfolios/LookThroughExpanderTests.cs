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

    private readonly Dictionary<Cnpj, StoredPortfolio> _portfolios = [];
    private readonly HashSet<Cnpj> _lateFunds = [];
    private readonly ExpandPortfoliosOptions _options = new();

    [Fact]
    public void The_weight_multiplies()
    {
        Add(Fund, 1_000, Quota(Master, 600), Asset(AssetKey.Cash, 400));
        Add(Master, 50_000, Asset(Petrobras, 5_000), Asset(Vale, 45_000));

        var portfolio = Expand();

        Assert.Equal([(Vale, 54m, 540m), (AssetKey.Cash, 40m, 400m), (Petrobras, 6m, 60m)], Lines(portfolio));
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
    public void Liabilities_subtract_and_futures_stay_out_of_the_sum()
    {
        var future = AssetKey.Create("FUTURE", "WINZ26");
        Add(Fund, 1_000, Quota(Master, 500), Asset(AssetKey.Cash, 500));
        Add(Master, 1_000, Asset(Petrobras, 1_200), Line(AssetKey.Payable, HoldingKind.Liability, -200), Line(future, HoldingKind.Derivative, 4_000));

        var portfolio = Expand();

        Assert.Equal(
            [
                new LookThroughHolding(Petrobras, HoldingKind.Asset, null, 600, 60),
                new LookThroughHolding(AssetKey.Cash, HoldingKind.Asset, null, 500, 50),
                new LookThroughHolding(AssetKey.Payable, HoldingKind.Liability, null, -100, -10),
                new LookThroughHolding(future, HoldingKind.Derivative, null, 2_000, null),
            ],
            portfolio.Holdings);
        Assert.Equal(0, portfolio.UndetailedPercentage);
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
    public void The_hash_changes_only_with_the_content()
    {
        Add(Fund, 1_000, Quota(Master, 1_000));
        Add(Master, 1_000, Asset(Petrobras, 1_000));
        var hash = Expand().ComputeContentHash();
        Assert.Equal(hash, Expand().ComputeContentHash());

        Add(Master, 1_000, Asset(Petrobras, 999), Asset(Vale, 1));
        Assert.NotEqual(hash, Expand().ComputeContentHash());
    }

    private LookThroughPortfolio Expand() => LookThroughExpander.Expand(Fund, new StoredMonth(_portfolios, _lateFunds), _options);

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
