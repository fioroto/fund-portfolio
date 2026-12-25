using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.ImportPortfolios;

public sealed class KnownAssetsTests
{
    private static readonly AssetKey Bova11Fund = AssetKey.Fund(Cnpj.Parse("10406511000161"));

    private readonly KnownAssets _knownAssets = new([]);

    public KnownAssetsTests()
    {
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Equity("BPAC11"), AssetType.Unit, "BPAC11", "BTGP BANCO UNT N2"));
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Debenture("AEGPB7"), AssetType.Debenture, "AEGPB7", "DEB"));
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Equity("BOVA11"), AssetType.Etf, "BOVA11"));
        _knownAssets.Observe(new IdentifiedAsset(Bova11Fund.ToShort(), AssetType.Etf, "BOVA11", "ISHARES IBOVESPA"));
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Foreign("VALE"), AssetType.Foreign, "VALE"));
    }

    [Theory]
    [InlineData("BPAC11", "EQUITY|BPAC11", nameof(Application.Share))]
    [InlineData("BPAC11 - BANCO BTG PACTUAL SA - BPAC11", "EQUITY|BPAC11", nameof(Application.Share))]
    [InlineData("AEGPB7 - AEGEA SANEAMENTO E PARTICIPACOES S.A. - AEGPB7", "DEBENTURE|AEGPB7", nameof(Application.Debenture))]
    [InlineData("DEB INCENT TRIBUTADA - AEGEA SANEAMENTO - aegpb7", "DEBENTURE|AEGPB7", nameof(Application.Debenture))]
    public void An_asset_filed_as_other_is_the_one_that_its_text_names(string text, string expectedKey, string expectedApplication)
    {
        var position = _knownAssets.Identify(Other(text));

        Assert.Equal((expectedKey, expectedApplication), (position.Asset.Key.Value, position.Application.ToString()));
        Assert.Equal((100m, 2m), (position.Value, position.Quantity));
    }

    [Theory]
    [InlineData("TFLE19")]
    [InlineData("VALE")]
    [InlineData("VALORES A PAGAR - POSIÇÃO VENDIDA DE BPAC11")]
    [InlineData("SWAP - BPAC11 X CDIE - 15/03/2027")]
    [InlineData("CRIPTOATIVOS")]
    public void Anything_else_stays_as_declared(string text)
    {
        var position = Other(text);

        Assert.Same(position, _knownAssets.Identify(position));
    }

    [Fact]
    public void A_share_among_the_liabilities_is_a_short_position()
    {
        var position = _knownAssets.Identify(Liability("BOVA11 - ISHARES BOVA CI - BOVA11"));

        Assert.Equal((Bova11Fund.ToShort(), Application.BorrowedShare, -100m), (position.Asset.Key, position.Application, position.Value));
        Assert.Equal(AssetKey.OtherLiability, _knownAssets.Identify(Liability("AEGPB7")).Asset.Key);
        Assert.Equal(AssetKey.OtherLiability, _knownAssets.Identify(Liability(null)).Asset.Key);
    }

    [Theory]
    [InlineData("EQUITY|BOVA11", "FUND|10406511000161")]
    [InlineData("SHORT|EQUITY|BOVA11", "SHORT|FUND|10406511000161")]
    [InlineData("FUND|02584094000119", "FUND|10406511000161")]
    [InlineData("FUND|10406511000161", "FUND|10406511000161")]
    public void A_quota_belongs_to_the_fund_that_most_lines_name(string declaredKey, string expectedKey)
    {
        // Some managers write no CNPJ next to the code, and some write the one of the exchange.
        _knownAssets.Observe(new IdentifiedAsset(Bova11Fund, AssetType.Etf, "BOVA11"));
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Fund(Cnpj.Parse("02584094000119")), AssetType.Fund, "BOVA11"));
        var declared = new Position(new IdentifiedAsset(new AssetKey(declaredKey), AssetType.Etf, "BOVA11"), Application.Share, 100, 2);

        Assert.Equal(expectedKey, _knownAssets.Identify(declared).Asset.Key.Value);
    }

    [Fact]
    public void A_code_too_short_to_name_an_issuer_does_not_stop_the_month()
    {
        var debenture = new IdentifiedAsset(AssetKey.Debenture("DEB"), AssetType.Debenture, "DEB");

        _knownAssets.Observe(debenture);

        Assert.Equal(debenture, _knownAssets.Identify(debenture));
    }

    [Fact]
    public void The_CNPJ_of_the_exchange_comes_with_the_codes_of_many_funds()
    {
        var exchange = AssetKey.Fund(Cnpj.Parse("02584094000119"));
        var shoppingFund = AssetKey.Fund(Cnpj.Parse("17554274000125"));
        _knownAssets.Observe(new IdentifiedAsset(exchange, AssetType.Fund, "VISC11"));
        _knownAssets.Observe(new IdentifiedAsset(exchange, AssetType.Fund, "VGHF11"));
        _knownAssets.Observe(new IdentifiedAsset(shoppingFund, AssetType.Fund, "VISC11"));

        // Nobody wrote the right CNPJ next to VGHF11, so only the code is certain.
        Assert.Equal(shoppingFund, _knownAssets.Identify(new IdentifiedAsset(exchange, AssetType.Fund, "VISC11")).Key);
        Assert.Equal(AssetKey.Equity("VGHF11"), _knownAssets.Identify(new IdentifiedAsset(exchange, AssetType.Fund, "VGHF11")).Key);
    }

    [Fact]
    public void One_line_with_the_wrong_CNPJ_does_not_take_it_from_its_fund()
    {
        var logisticsFund = new IdentifiedAsset(AssetKey.Fund(Cnpj.Parse("11728688000147")), AssetType.Fund, "HGLG11");
        _knownAssets.Observe(logisticsFund);
        _knownAssets.Observe(logisticsFund with { Code = "HGLG12" });
        _knownAssets.Observe(logisticsFund with { Code = "BTLG11" });

        Assert.Equal(logisticsFund, _knownAssets.Identify(logisticsFund));
        Assert.Equal(AssetKey.Equity("BTLG11"), _knownAssets.Identify(logisticsFund with { Code = "BTLG11" }).Key);
    }

    [Fact]
    public void The_code_in_the_list_of_funds_wins_over_every_line()
    {
        var knownAssets = new KnownAssets([new(Cnpj.Parse("10406511000161"), "BOVA11"), new(Cnpj.Parse("19909560000191"), null)]);
        var declared = new Position(new IdentifiedAsset(AssetKey.Equity("BOVA11"), AssetType.Etf, "BOVA11"), Application.Share, 100, 2);
        knownAssets.Observe(declared.Asset);

        Assert.Equal(Bova11Fund, knownAssets.Identify(declared).Asset.Key);
    }

    [Fact]
    public void A_unit_that_one_line_takes_for_a_quota_is_still_a_unit()
    {
        var wrong = new IdentifiedAsset(Bova11Fund, AssetType.Fund, "BPAC11");
        _knownAssets.Observe(new IdentifiedAsset(AssetKey.Equity("BPAC11"), AssetType.Unit, "BPAC11"));
        _knownAssets.Observe(wrong);

        Assert.Equal(AssetKey.Equity("BPAC11"), _knownAssets.Identify(new Position(wrong, Application.Share, 100, 2)).Asset.Key);
    }

    [Fact]
    public void A_line_with_a_proper_type_does_not_change()
    {
        var payable = new Position(new IdentifiedAsset(AssetKey.Payable, AssetType.Payable, Name: "BPAC11"), Application.Payable, -100, null);

        Assert.Equal(payable, _knownAssets.Identify(payable));
    }

    private static Position Other(string text) =>
        new(new IdentifiedAsset(AssetKey.Create("OTHER", text), AssetType.Other, Name: text), Application.Other, 100, 2);

    private static Position Liability(string? text) =>
        new(new IdentifiedAsset(AssetKey.OtherLiability, AssetType.Payable, Name: text), Application.OtherLiability, -100, null);
}
