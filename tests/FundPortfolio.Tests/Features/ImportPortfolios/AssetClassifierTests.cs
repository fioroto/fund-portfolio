using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.ImportPortfolios;

public sealed class AssetClassifierTests
{
    private static readonly Cnpj Holder = Cnpj.Parse("20485420000112");
    private static readonly Cnpj IndexEtf = Cnpj.Parse("10406511000161");
    private static readonly Cnpj Fiagro = Cnpj.Parse("25382606000160");

    private readonly AssetClassifier _classifier = new(
        new Dictionary<Cnpj, CdaFund> { [IndexEtf] = new(IndexEtf, "ISHARES IBOVESPA CLASSE DE ÍNDICE", 1, IsEtf: true) },
        new HashSet<Cnpj> { Fiagro });

    [Theory]
    [InlineData("PETR4", "PETROBRAS PN", "EQUITY|PETR4")]
    [InlineData(null, "Ações - WEGE3", "EQUITY|WEGE3")]
    [InlineData(null, "BPAC11 - BANCO BTG PACTUAL SA - BPAC11", "EQUITY|BPAC11")]
    [InlineData(null, "SGPS/SGPS3/BRSGPSACNOR4", "EQUITY|SGPS3")]
    [InlineData("ALUP11T", null, "EQUITY|ALUP11")]
    [InlineData(null, "AAAU US EQUITY", "FOREIGN|AAAU")]
    [InlineData(null, "BTGP BANCO UNIT", "EQUITY|BTGP BANCO UNIT|30306294000145")]
    public void A_share_is_known_by_the_code_wherever_the_manager_wrote_it(string? code, string? text, string expected)
    {
        var position = _classifier.Classify(Line(Application.Share, "Ação ordinária") with
        {
            Code = code,
            Description = text,
            IssuerCnpj = Cnpj.Parse("30306294000145"),
        });

        Assert.Equal(expected, position.Asset.Key.Value);
    }

    [Fact]
    public void A_lent_share_is_the_same_asset_and_a_borrowed_one_is_its_short_side()
    {
        var own = _classifier.Classify(Line(Application.Share, "Ação ordinária") with { Code = "PETR3" });
        var lent = _classifier.Classify(Line(ApplicationRules.Parse("Ações e outros TVM cedidos em empréstimo"), "Ação ordinária") with { Description = "PETR3" });
        var borrowed = _classifier.Classify(Line(Application.BorrowedShare, "Ação ordinária") with { Code = "PETR3" });

        Assert.Equal(own.Asset.Key, lent.Asset.Key);
        Assert.Equal("SHORT|EQUITY|PETR3", borrowed.Asset.Key.Value);
        Assert.Equal(own.Asset.Key, borrowed.Asset.Key.Underlying);
        Assert.Equal(-1000, borrowed.Value);
    }

    [Fact]
    public void An_etf_bought_as_a_share_is_the_same_asset_as_its_quota()
    {
        var share = _classifier.Classify(Line(Application.Share, "Certificado de depósito de ações") with { Description = "BOVA11", IssuerCnpj = IndexEtf });
        var quota = _classifier.Classify(Line(Application.FundQuota, "Fundos de Índice") with { IssuerCnpj = IndexEtf, IssuerName = "BOVA" });

        Assert.Equal(AssetKey.Fund(IndexEtf), share.Asset.Key);
        Assert.Equal(share.Asset with { Code = null }, quota.Asset);
        Assert.Equal((AssetType.Etf, "BOVA11", "ISHARES IBOVESPA CLASSE DE ÍNDICE"), (share.Asset.Type, share.Asset.Code, share.Asset.Name));
    }

    [Theory]
    [InlineData("B3SA3")]
    [InlineData("AURA33")]
    [InlineData("PETR4")]
    public void A_share_is_not_a_quota_even_when_a_manager_filed_its_company_as_a_fund(string code)
    {
        var position = _classifier.Classify(Line(Application.Share, "Ação ordinária") with { Code = code, IssuerCnpj = Fiagro });

        Assert.Equal(AssetKey.Equity(code), position.Asset.Key);
    }

    [Fact]
    public void A_fund_does_not_hold_itself_even_when_it_writes_its_own_CNPJ_as_the_issuer()
    {
        var position = _classifier.Classify(Line(Application.Share, "Ação ordinária") with
        {
            Fund = Fiagro,
            Description = "Ações Rodovias Tietê",
            IssuerCnpj = Fiagro,
        });

        Assert.Null(position.Asset.Key.HeldFund);
        Assert.Equal(AssetType.Stock, position.Asset.Type);
    }

    [Fact]
    public void Only_cvm_says_what_an_etf_is()
    {
        var position = _classifier.Classify(Line(Application.FundQuota, "Fundos de Índice") with { IssuerCnpj = Fiagro, IssuerName = "URA FIAGRO" });

        Assert.Equal((AssetType.Fund, "URA FIAGRO"), (position.Asset.Type, position.Asset.Name));
    }

    [Theory]
    [InlineData("IAU", "9000105", "FOREIGN|IAU", "IAU", "9000105")]
    [InlineData("IAU US", "ISHARES GOLD TRUST", "FOREIGN|IAU", "IAU", "ISHARES GOLD TRUST")]
    [InlineData("QQQUS", "QQQ US", "FOREIGN|QQQ", "QQQ", null)]
    [InlineData("9000158", "VT US Equity", "FOREIGN|VT", "VT", null)]
    [InlineData("BRK/B", "*** A Definir ***", "FOREIGN|BRK/B", "BRK/B", "*** A Definir ***")]
    [InlineData("1", "BRK/B US Equity", "FOREIGN|BRK/B", "BRK/B", null)]
    [InlineData("1", "NVDA US - NVIDIA CORP - 1000", "FOREIGN|NVDA", "NVDA", "NVIDIA CORP")]
    [InlineData("1", "BROADCOM INC - 1000", "FOREIGN|1|BROADCOM INC", null, "BROADCOM INC")]
    [InlineData("82", "GALAXY BBG BITC ETF - KYG376981000 - NAV      - 1.000,32", "FOREIGN|82|GALAXY BBG BITC ETF - KYG376981000 - NAV", null, "GALAXY BBG BITC ETF - KYG376981000 - NAV")]
    [InlineData("9000032", "ISHARES CORE SP500", "FOREIGN|9000032|ISHARES CORE SP500", null, "ISHARES CORE SP500")]
    [InlineData("1", "RUSSELL 2000", "FOREIGN|1|RUSSELL 2000", null, "RUSSELL 2000")]
    public void A_foreign_asset_is_known_by_the_ticker_or_else_by_the_name(string code, string name, string key, string? ticker, string? expectedName)
    {
        // The date is made up, and changes from one lot to the next.
        var line = Line(Application.Foreign, "Fundos Offshore") with { Code = code, IssuerName = name, MaturityDate = new DateOnly(2049, 12, 31) };

        var asset = _classifier.Classify(line).Asset;

        Assert.Equal((key, ticker, expectedName), (asset.Key.Value, asset.Code, asset.Name));
        Assert.Equal(asset, _classifier.Classify(line with { MaturityDate = new DateOnly(2050, 1, 1) }).Asset);
    }

    [Fact]
    public void Two_foreign_bonds_with_the_same_code_differ_by_the_maturity()
    {
        var line = Line(Application.Foreign, "Bonds e Treasury") with { Code = "TREAS", IssuerName = "TREASURY BILL" };

        Assert.Equal("FOREIGN|TREAS|TREASURY BILL|2027-01-21", Key(line with { MaturityDate = new DateOnly(2027, 1, 21) }));
        Assert.Equal("FOREIGN|TREAS|TREASURY BILL|2027-03-18", Key(line with { MaturityDate = new DateOnly(2027, 3, 18) }));
    }

    [Fact]
    public void A_government_bond_is_known_by_code_and_maturity_and_a_repo_is_not_a_bond()
    {
        var bond = Line(Application.GovernmentBond) with { Code = "210100", MaturityDate = new DateOnly(2028, 9, 1) };

        Assert.Equal("BOND|210100|2028-09-01", Key(bond));
        Assert.Equal("REPO", Key(bond with { Application = Application.Repo }));
    }

    [Fact]
    public void A_debenture_is_known_by_the_code_or_else_by_issuer_and_terms()
    {
        var line = Line(Application.Debenture, "Debênture simples");

        Assert.Equal("DEBENTURE|RENTA5", Key(line with { Code = "RENTA5", Description = "DEB" }));
        Assert.Equal("DEBENTURE|AEGPB5", Key(line with { Description = "DEBENTURE AEGPB5" }));
        Assert.Equal(
            "DEBENTURE|DEBENTURE SIMPLES|CETIP - DEBENTURE|12321274000161|2031-06-10",
            Key(line with { Description = "CETIP - DEBENTURE", IssuerCnpj = Cnpj.Parse("12321274000161"), MaturityDate = new DateOnly(2031, 6, 10) }));
    }

    [Fact]
    public void Two_deposits_in_the_same_bank_differ_by_maturity_and_rate()
    {
        var line = Line(Application.Deposit, "CDB/ RDB") with
        {
            IssuerCnpj = Cnpj.Parse("30306294000145"),
            MaturityDate = new DateOnly(2027, 11, 11),
            IndexCode = "DI1",
            IndexPercentage = 100,
            Spread = 0.49m,
        };

        Assert.Equal("DEPOSIT|CDB/ RDB|30306294000145|2027-11-11|DI1|100|0.49", Key(line));
        Assert.NotEqual(Key(line), Key(line with { Spread = 0.5m }));
        Assert.NotEqual(Key(line), Key(line with { MaturityDate = new DateOnly(2027, 11, 12) }));
    }

    [Theory]
    [InlineData(nameof(Application.BoughtOption), "OPTION|B3SAL16|2026-12-18")]
    [InlineData(nameof(Application.WrittenOption), "SHORT|OPTION|B3SAL16|2026-12-18")]
    [InlineData(nameof(Application.BoughtFuture), "FUTURE|B3SAL16|2026-12-18")]
    [InlineData(nameof(Application.SoldFuture), "SHORT|FUTURE|B3SAL16|2026-12-18")]
    [InlineData(nameof(Application.Forward), "FORWARD|B3SAL16|2026-12-18")]
    [InlineData(nameof(Application.ForwardObligation), "FORWARD_OBLIGATION|B3SAL16|2026-12-18")]
    public void The_two_sides_of_a_derivative_are_different_assets(string application, string expected) =>
        Assert.Equal(expected, Key(Line(Enum.Parse<Application>(application)) with { Code = "B3SAL16", MaturityDate = new DateOnly(2026, 12, 18) }));

    [Fact]
    public void The_same_contract_has_one_key_whatever_the_manager_writes()
    {
        Assert.Equal("FUTURE|DI1F28", Key(Line(Application.BoughtFuture) with { Code = "DI1FUTF28", MaturityDate = new DateOnly(2028, 1, 3) }));
        Assert.Equal("FUTURE|DI1F28", Key(Line(Application.BoughtFuture) with { Description = "DI FUTURO BMF - 03/01/2028" }));
        Assert.Equal("OPTION|ABEVE154|2026-05-15", Key(Line(Application.BoughtOption) with { Code = "ABEVE154", MaturityDate = new DateOnly(2026, 5, 15) }));
        Assert.Equal("OPTION|ABEVE154|2026-05-15", Key(Line(Application.BoughtOption) with { Description = "ABEVE154 - 15/05/2026" }));
    }

    [Fact]
    public void Without_a_code_the_type_tells_the_call_from_the_put_of_the_same_company()
    {
        var call = Line(Application.BoughtOption, "Opção de compra") with { Description = "COSAN S.A.1" };

        Assert.Equal("OPTION|OPCAO DE COMPRA|COSAN S.A.1", Key(call));
        Assert.Equal("OPTION|OPCAO DE VENDA|COSAN S.A.1", Key(call with { SecurityType = "Opção de venda" }));
        Assert.Equal("SHORT|OPTION|OPCAO DE COMPRA|COSAN S.A.1", Key(call with { Application = Application.WrittenOption }));
    }

    [Theory]
    [InlineData(nameof(Application.Share), 1000)]
    [InlineData(nameof(Application.GovernmentBond), 1000)]
    [InlineData(nameof(Application.Repo), null)]
    [InlineData(nameof(Application.Cash), null)]
    [InlineData(nameof(Application.SwapPayable), null)]
    public void Cash_and_repos_have_no_quantity(string application, int? expected) =>
        Assert.Equal(expected, _classifier.Classify(Line(Enum.Parse<Application>(application)) with { Code = "210100" }).Quantity);

    private string Key(CdaLine line) => _classifier.Classify(line).Asset.Key.Value;

    private static CdaLine Line(Application application, string securityType = "") =>
        new() { Fund = Holder, Application = application, SecurityType = securityType, Quantity = 1000, MarketValue = 1000 };
}
