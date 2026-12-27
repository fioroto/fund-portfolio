using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.ImportPortfolios;

public sealed class SharePricesTests
{
    private static readonly Cnpj BtgPactual = Cnpj.Parse("30306294000145");
    private static readonly Cnpj Vale = Cnpj.Parse("33592510000154");

    private readonly SharePrices _prices = new(maxDifference: 0.005m);

    public SharePricesTests()
    {
        ObserveThreeTimes("BPAC11", 47.10m, BtgPactual);
        ObserveThreeTimes("BPAC3", 23.50m, BtgPactual);
        ObserveThreeTimes("BPAC5", 11.80m, BtgPactual);
        ObserveThreeTimes("VALE3", 47.10m, Vale);
    }

    [Fact]
    public void A_line_without_code_is_the_share_of_that_company_with_that_price()
    {
        var position = _prices.Identify(Declare(value: 4_712_000, quantity: 100_000, BtgPactual, Application.Other));

        Assert.Equal((AssetKey.Equity("BPAC11"), "BPAC11", Application.Share), (position.Asset.Key, position.Asset.Code, position.Application));
        Assert.Equal((4_712_000m, 100_000m), (position.Value, position.Quantity));
    }

    [Fact]
    public void A_borrowed_share_stays_on_the_other_side()
    {
        var position = _prices.Identify(Declare(value: 47_100, quantity: 1_000, BtgPactual, Application.BorrowedShare));

        Assert.Equal((AssetKey.Equity("BPAC11").ToShort(), -47_100m), (position.Asset.Key, position.Value));
    }

    [Theory]
    [InlineData(48.10, "30306294000145")]
    [InlineData(1.25, "30306294000145")]
    [InlineData(47.10, "60746948000112")]
    [InlineData(47.10, null)]
    public void Any_other_price_or_company_stays_as_declared(double price, string? issuer)
    {
        var position = Declare((decimal)price * 1_000, quantity: 1_000, Cnpj.ParseOrNull(issuer));

        Assert.Same(position, _prices.Identify(position));
    }

    [Fact]
    public void Two_shares_with_the_same_price_say_nothing()
    {
        ObserveThreeTimes("BPAC12", 47.05m, BtgPactual);
        var position = Declare(value: 47_100, quantity: 1_000, BtgPactual);

        Assert.Same(position, _prices.Identify(position));
    }

    [Fact]
    public void A_share_that_never_comes_with_its_company_counts_too()
    {
        // In December 2025 the share of Americanas cost 5.13, and its warrant 5.12. Only the warrant came with the CNPJ.
        var americanas = Cnpj.Parse("00776574000156");
        ObserveThreeTimes("AMER11", 5.12m, americanas);
        ObserveThreeTimes("AMER3", 5.13m, issuer: null);
        var position = Declare(value: 5_130, quantity: 1_000, americanas);

        Assert.Same(position, _prices.Identify(position));
    }

    [Fact]
    public void A_warrant_may_have_the_price_of_the_share()
    {
        var position = Declare(value: 47_100, quantity: 1_000, BtgPactual, securityType: "Bônus de subscrição");

        Assert.Same(position, _prices.Identify(position));
    }

    [Fact]
    public void A_wrong_company_next_to_a_code_does_not_hide_the_others()
    {
        _prices.Observe(Declare(value: 41, quantity: 1, BtgPactual, code: "PETR4"));

        Assert.Equal(AssetKey.Equity("BPAC11"), _prices.Identify(Declare(value: 47_100, quantity: 1_000, BtgPactual)).Asset.Key);
    }

    [Fact]
    public void Two_lines_are_not_enough_to_know_a_price()
    {
        var bradesco = Cnpj.Parse("60746948000112");
        _prices.Observe(Declare(value: 15, quantity: 1, bradesco, code: "BBDC4"));
        _prices.Observe(Declare(value: 15, quantity: 1, bradesco, code: "BBDC4"));
        var position = Declare(value: 15_000, quantity: 1_000, bradesco);

        Assert.Same(position, _prices.Identify(position));
    }

    private void ObserveThreeTimes(string code, decimal price, Cnpj? issuer)
    {
        foreach (var fund in Enumerable.Range(1, 3))
        {
            _prices.Observe(Declare(price * fund, fund, issuer, code: code));
        }
    }

    private static Position Declare(
        decimal value,
        decimal quantity,
        Cnpj? issuer,
        Application application = Application.Share,
        string? code = null,
        string securityType = "Recibo de subscrição") =>
        new AssetClassifier(new Dictionary<Cnpj, CdaFund>(), new HashSet<Cnpj>()).Classify(new CdaLine
        {
            Fund = Cnpj.Parse("20485420000112"),
            Application = application,
            SecurityType = code is null ? securityType : "Ação ordinária",
            Code = code,
            Description = code is null ? "BTGP BANCO UNIT" : null,
            IssuerCnpj = issuer,
            Quantity = quantity,
            MarketValue = value,
        });
}
