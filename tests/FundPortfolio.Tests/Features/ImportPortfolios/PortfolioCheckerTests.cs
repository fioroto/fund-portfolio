using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.ImportPortfolios;

public sealed class PortfolioCheckerTests
{
    private static readonly Cnpj Fund = Cnpj.Parse("20485420000112");
    private static readonly DateOnly Month = new(2026, 11, 30);
    private static readonly ImportPortfoliosOptions Options = new();

    private readonly SharePrices _prices = new(Options.MaxPriceDifference);

    [Fact]
    public void Own_and_lent_shares_are_one_holding_and_liabilities_subtract()
    {
        var portfolio = Check(1000, Share("PETR3", 184), Share("PETR3", 270), Share("VALE3", 566), Other(Application.Payable, 20));

        Assert.Null(portfolio.RejectionReason);
        Assert.Equal(
            [("EQUITY|VALE3", HoldingKind.Asset, 56.6m), ("EQUITY|PETR3", HoldingKind.Asset, 45.4m), ("PAYABLE", HoldingKind.Liability, -2m)],
            portfolio.Holdings.Select(holding => (holding.AssetKey.Value, holding.Kind, holding.Weight!.Value)));
        Assert.Equal(454, portfolio.Holdings[1].Quantity);
        Assert.Equal(0, portfolio.UndetailedPercentage);
    }

    [Fact]
    public void A_future_counts_when_the_portfolio_only_closes_with_it()
    {
        var portfolio = Check(1000, Share("VALE3", 980), Other(Application.BoughtFuture, 20));

        Assert.Equal(("FUTURE|WDOF27", HoldingKind.Asset, 2m), Describe(portfolio.Holdings[^1]));
        Assert.Equal(0, portfolio.UndetailedPercentage);
    }

    [Fact]
    public void A_future_declared_by_the_value_of_the_contract_stays_out_of_the_sum()
    {
        var portfolio = Check(1000, Share("VALE3", 1000), Other(Application.SoldFuture, 5000));

        Assert.Equal(("SHORT|FUTURE|WDOF27", HoldingKind.Derivative, null), Describe(portfolio.Holdings[^1]));
        Assert.Equal((100m, 0m), (portfolio.Holdings.Sum(holding => holding.Weight), portfolio.UndetailedPercentage));
    }

    [Fact]
    public void Futures_and_swaps_are_decided_apart()
    {
        var portfolio = Check(1000, Share("VALE3", 1030), Other(Application.BoughtFuture, 7000), Other(Application.SwapPayable, 30));

        Assert.Equal(["EQUITY|VALE3", "SWAP|WDOFF27"], portfolio.Holdings.Where(holding => holding.Weight is not null).Select(holding => holding.AssetKey.Value));
    }

    [Theory]
    [InlineData(1000, 0, null)]
    [InlineData(960, 4, null)]
    [InlineData(1040, -4, null)]
    [InlineData(940, 6, "The weights add up to 94.00 % of the net asset value.")]
    [InlineData(1288.7, -28.87, "The weights add up to 128.87 % of the net asset value.")]
    public void A_portfolio_that_misses_more_than_the_limit_is_rejected(double total, double undetailed, string? reason)
    {
        var portfolio = Check(1000, Share("VALE3", (decimal)total));

        Assert.Equal(((decimal)undetailed, reason), (portfolio.UndetailedPercentage, portfolio.RejectionReason));
        Assert.Equal(reason is null, portfolio.Holdings.Count > 0);
    }

    [Theory]
    [InlineData(1000, "The net asset value is that of the last portfolio, to the cent.")]
    [InlineData(999.99, null)]
    [InlineData(0, null)]
    public void The_last_portfolio_delivered_again_is_rejected(double lastNetAssetValue, string? reason)
    {
        var portfolio = PortfolioChecker.Check(Declare(1000, Share("VALE3", 1000)), _prices, (decimal)lastNetAssetValue, Options);

        Assert.Equal(reason, portfolio.RejectionReason);
        Assert.Equal(reason is null, portfolio.Holdings.Count > 0);
    }

    [Fact]
    public void A_fund_without_net_asset_value_is_rejected() =>
        Assert.Equal("The net asset value is not positive.", Check(0, Share("VALE3", 10)).RejectionReason);

    [Fact]
    public void What_is_hidden_is_part_of_the_sum_with_the_sign_of_its_group()
    {
        var declared = Declare(1000, Share("VALE3", 700));
        declared.HiddenLines.Add(new CdaHiddenLine(Fund, Application.Share, 350, new DateOnly(2027, 1, 31)));
        declared.HiddenLines.Add(new CdaHiddenLine(Fund, Application.WrittenOption, 50, new DateOnly(2027, 2, 28)));

        var portfolio = PortfolioChecker.Check(declared, _prices, lastNetAssetValue: 0, Options);

        Assert.Null(portfolio.RejectionReason);
        Assert.Equal((30m, 40m, 0m), (portfolio.HiddenPercentage, portfolio.GrossHiddenPercentage, portfolio.UndetailedPercentage));
        Assert.Equal(new DateOnly(2027, 2, 28), portfolio.HiddenUntil);
    }

    [Fact]
    public void A_quantity_that_disagrees_with_the_price_of_the_other_funds_is_dropped()
    {
        foreach (var fund in Enumerable.Range(0, 3))
        {
            _prices.Observe(Share("VALE3", 5760 + fund, quantity: 100));
        }

        var right = Check(1000, Share("VALE3", 576.2m, quantity: 10), Share("ITSA4", 423.8m, quantity: 5));
        var wrong = Check(1000, Share("VALE3", 576.2m, quantity: 1000), Share("ITSA4", 423.8m, quantity: 5));

        Assert.Equal([10, 5], right.Holdings.Select(holding => holding.Quantity));
        Assert.Equal([null, 5], wrong.Holdings.Select(holding => holding.Quantity));
        Assert.Equal(right.Holdings.Select(holding => holding.Weight), wrong.Holdings.Select(holding => holding.Weight));
    }

    [Theory]
    [InlineData(10, 49, false)]
    [InlineData(10, 51, true)]
    [InlineData(9, 100, false)]
    public void The_portfolio_of_another_month_is_rejected(int funds, int percentage, bool isRejected)
    {
        // The manager delivered August with the prices of July: VALE3 at 76.28, when every other fund has it at 77.85.
        foreach (var fund in Enumerable.Range(1, funds))
        {
            _prices.Observe(Share("VALE3", 77.85m * fund, quantity: fund));
        }

        var portfolio = Check(100 * 76.28m, Share("VALE3", percentage * 76.28m, quantity: percentage), Share("ITSA4", (100 - percentage) * 76.28m));

        Assert.Equal(
            isRejected ? "51.00 % of the net asset value is in shares whose price differs from the other funds." : null,
            portfolio.RejectionReason);
        Assert.Equal(isRejected, portfolio.Holdings.Count == 0);
    }

    [Theory]
    [InlineData("NVDC34", "BDR não patrocinado")]
    [InlineData("ONCO11", "Bônus de subscrição")]
    public void Each_manager_makes_its_own_price_for_what_trades_little(string code, string securityType)
    {
        foreach (var fund in Enumerable.Range(1, 10))
        {
            _prices.Observe(Share(code, 20 * fund, quantity: fund, securityType));
        }

        var portfolio = Check(1000, Share(code, 1000, quantity: 40, securityType));

        Assert.Null(portfolio.RejectionReason);
        Assert.Null(portfolio.Holdings.Single().Quantity);
    }

    [Theory]
    [InlineData(20, 10, false)]
    [InlineData(20, 11, true)]
    [InlineData(19, 19, false)]
    public void When_most_portfolios_fail_it_is_the_file_that_changed(int portfolios, int failures, bool isRefused)
    {
        var month = new CdaMonth(
            Month,
            [.. Enumerable.Range(1, portfolios).Select(index => Declare(netAssetValue: index <= failures ? 1_000 : 100, Share("ITSA4", 100)))],
            Assets: [],
            _prices);

        var error = Record.Exception(() => PortfolioChecker.CheckAll(month, new Dictionary<Cnpj, decimal>(), Options));

        Assert.Equal(isRefused ? "11 of the 20 portfolios fail the checks." : null, error?.Message);
    }

    [Fact]
    public void The_hash_changes_only_with_the_content()
    {
        var hash = Check(1000, Share("VALE3", 600), Share("ITSA4", 400)).ComputeContentHash();

        Assert.Equal(hash, Check(1000.00m, Share("ITSA4", 400.0m), Share("VALE3", 600)).ComputeContentHash());
        Assert.NotEqual(hash, Check(1000, Share("VALE3", 601), Share("ITSA4", 399)).ComputeContentHash());
    }

    private CheckedPortfolio Check(decimal netAssetValue, params Position[] positions) =>
        PortfolioChecker.Check(Declare(netAssetValue, positions), _prices, lastNetAssetValue: 0, Options);

    private static DeclaredPortfolio Declare(decimal netAssetValue, params Position[] positions)
    {
        var declared = new DeclaredPortfolio(new CdaFund(Fund, "FUND", netAssetValue, IsEtf: false), Month);
        declared.Positions.AddRange(positions);
        return declared;
    }

    private static (string Key, HoldingKind Kind, decimal? Weight) Describe(Holding holding) =>
        (holding.AssetKey.Value, holding.Kind, holding.Weight);

    private static Position Share(string ticker, decimal value, decimal? quantity = null, string securityType = "Ação ordinária") =>
        Classify(new CdaLine { Fund = Fund, Application = Application.Share, SecurityType = securityType, Code = ticker, MarketValue = value, Quantity = quantity ?? value });

    private static Position Other(Application application, decimal value) =>
        Classify(new CdaLine { Fund = Fund, Application = application, Code = "WDOFF27", MarketValue = value });

    private static Position Classify(CdaLine line) => new AssetClassifier(new Dictionary<Cnpj, CdaFund>(), new HashSet<Cnpj>()).Classify(line);
}
