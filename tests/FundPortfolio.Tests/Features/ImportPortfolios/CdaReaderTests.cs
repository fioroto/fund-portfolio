using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.Ingestion.Shared;
using FundPortfolio.Tests.Support;

namespace FundPortfolio.Tests.Features.ImportPortfolios;

/// <summary>Reads the real excerpt and compares it with what the managers declared.</summary>
public sealed class CdaReaderTests
{
    private const string HiddenEtfHeader =
        "TP_FUNDO_CLASSE;CNPJ_FUNDO_CLASSE;DENOM_SOCIAL;DT_COMPTC;ID_DOC;TP_APLIC;VL_VENDA_NEGOC;VL_AQUIS_NEGOC;VL_MERC_POS_FINAL;VL_CUSTO_POS_FINAL;DT_CONFID_APLIC";

    private static readonly ImportPortfoliosOptions Options = new();

    private static readonly FundList FundList = ListOf(
        CdaExcerpt.Bova11, CdaExcerpt.Ivvb11, CdaExcerpt.ShortTreasuryEtf, CdaExcerpt.DebentureEtf, CdaExcerpt.FeederFund);

    [Fact]
    public void Every_portfolio_of_the_excerpt_closes()
    {
        var month = Read(CdaExcerpt.Load());

        Assert.Equal(new DateOnly(2026, 11, 30), month.ReferenceDate);
        Assert.Equal(6, month.Portfolios.Count);
        Assert.All(month.Portfolios, portfolio =>
        {
            var checkedPortfolio = Check(month, portfolio);
            Assert.Null(checkedPortfolio.RejectionReason);
            Assert.InRange(checkedPortfolio.UndetailedPercentage, -0.5m, 0.5m);
        });
    }

    [Fact]
    public void Ivvb11_is_a_single_foreign_etf()
    {
        var portfolio = Check(CdaExcerpt.Ivvb11);

        Assert.Equal(["FOREIGN|9000032|ISHARES CORE SP500", "CASH", "RECEIVABLE", "PAYABLE"], portfolio.Holdings.Select(holding => holding.AssetKey.Value));
        Assert.Equal([99.873317m, 0.142940m, 0.016793m, -0.033050m], portfolio.Holdings.Select(holding => holding.Weight));
    }

    [Fact]
    public void Bova11_adds_the_lent_shares_to_its_own()
    {
        var portfolio = Check(CdaExcerpt.Bova11);

        // 1.84 % in the portfolio and 2.70 % lent.
        Assert.Equal(4.535216m, portfolio.Holdings.Single(holding => holding.AssetKey == AssetKey.Equity("PETR3")).Weight);
        Assert.Equal(
            ["ITUB4", "VALE3", "PETR4", "AXIA3", "PETR3", "SBSP3", "ITSA4", "B3SA3", "BBDC4"],
            portfolio.Holdings.Take(9).Select(holding => holding.AssetKey.Value["EQUITY|".Length..]));
    }

    [Fact]
    public void A_share_filed_as_other_adds_to_the_same_share_filed_properly()
    {
        // This ETF files its own BPAC11 as "Outras aplicações", and the lent one as a subscription receipt.
        var month = CdaReader.Read(new MemoryStream(CdaExcerpt.Load().ToZip()), "202611", ListOf("06323688000127"), Options);

        var positions = Assert.Single(month.Portfolios).Positions;
        Assert.Equal([AssetKey.Equity("BPAC11"), AssetKey.Equity("BPAC11")], positions.Select(position => position.Asset.Key));
        Assert.Equal(34_772_336.00m, positions.Sum(position => position.Value));
        Assert.All(positions, position => Assert.True(month.SharePrices.Confirms(position)));
    }

    [Fact]
    public void A_share_without_its_code_is_found_by_the_company_and_the_price()
    {
        // This ETF calls the unit of a bank a subscription receipt, and leaves the code out.
        const string Etf = "CLASSES FIIM;34.606.480/0001-50;BB ETF IBOVESPA FUNDO DE ÍNDICE RESPONSABILIDADE LIMITADA;2026-11-30;1399654;2792264685.76";
        const string Unit = "Outras aplicações;Recibo de subscrição;N;Para negociação;0.000000;0.00;40194.000000;2232022.03;1326685.000000;81126787.75;;;;BTGP BANCO UNIT;;PJ;30306294000145;BCO BTG PACTUAL SA;;;;;;;";
        var month = CdaReader.Read(
            new MemoryStream(CdaExcerpt.Load().AddLine("cda_fie", $"{Etf};{Unit}").ToZip()), "202611", ListOf("34606480000150"), Options);

        var position = Assert.Single(Assert.Single(month.Portfolios).Positions);
        Assert.Equal((AssetKey.Equity("BPAC11"), 81_126_787.75m), (position.Asset.Key, position.Value));
        Assert.Contains(month.Assets, item => item.Asset.AssetKey == AssetKey.Equity("BPAC11"));
    }

    [Fact]
    public void Each_maturity_of_a_government_bond_is_a_line()
    {
        var portfolio = Check(CdaExcerpt.ShortTreasuryEtf);

        Assert.Equal(
            ["BOND|210100|2027-03-01", "BOND|210100|2027-09-01", "BOND|210100|2028-03-01", "BOND|210100|2028-09-01", "BOND|210100|2029-03-01"],
            portfolio.Holdings.Take(5).Select(holding => holding.AssetKey.Value).Order(StringComparer.Ordinal));
        Assert.All(portfolio.Holdings.Take(5), holding => Assert.Equal(20m, Math.Round(holding.Weight!.Value)));
        Assert.Contains(portfolio.Holdings, holding => holding.AssetKey == AssetKey.Repo);
    }

    [Fact]
    public void The_master_is_followed_because_a_fund_of_the_list_holds_it()
    {
        var month = Read(CdaExcerpt.Load());

        var feeder = Check(month, month.Portfolios.Single(portfolio => portfolio.Fund.Cnpj.Value == CdaExcerpt.FeederFund));
        Assert.Equal(("FUND|20485420000112", 99.49m), (feeder.Holdings[0].AssetKey.Value, Math.Round(feeder.Holdings[0].Weight!.Value, 2)));
        Assert.Contains(month.Portfolios, portfolio => portfolio.Fund.Cnpj.Value == CdaExcerpt.MasterFund);
    }

    [Fact]
    public void Other_funds_tell_the_isin_and_the_short_name_that_the_etf_does_not_give()
    {
        var month = Read(CdaExcerpt.Load());

        Assert.Contains(month.Assets, item => item.Asset is { AssetKey.Value: "EQUITY|BBAS3", Isin: "BRBBASACNOR3", DeclaredName: not null });
        Assert.Contains(month.Assets, item => item.Asset is { AssetKey.Value: "BOND|210100|2028-09-01", Isin: not null });
        Assert.Contains(month.Assets, item => item.Asset is { AssetKey.Value: "DEBENTURE|RENTA5", StartDate: { Year: 2023, Month: 8, Day: 11 }, MaturityDate: not null });
    }

    [Fact]
    public void What_the_funds_say_goes_to_the_asset_that_the_code_stands_for()
    {
        // A FIDC wrote the CNPJ of the old exchange as a fund, and an ETF wrote it next to the codes of two FIIs that it lent.
        const string Fund = "CLASSES - FIF;13.143.665/0001-04;WM OPT FEEDER I;2026-11-30";
        const string Exchange = "02.584.094/0001-19;BOLSA DE VALORES";
        var month = Read(CdaExcerpt.Load()
            .AddLine("cda_fi_BLC_2", $"{Fund};Cotas de Fundos;Fundo de Investimento e de Cotas;N;;;;;;1;100;;;02.584.094/0001-19;;BOLSA DE VALORES")
            .AddLine("cda_fi_BLC_8", $"{Fund};Ações e outros TVM cedidos em empréstimo;Ação ordinária;N;;;;;;1;100;;;VGHF11;PJ;{Exchange}")
            .AddLine("cda_fi_BLC_8", $"{Fund};Ações e outros TVM cedidos em empréstimo;Ação ordinária;N;;;;;;1;100;;;VISC11;PJ;{Exchange}"));

        var feeder = month.Portfolios.Single(portfolio => portfolio.Fund.Cnpj.Value == CdaExcerpt.FeederFund);
        Assert.Contains(feeder.Positions, position => position.Asset.Key == AssetKey.Equity("VGHF11"));
        Assert.Contains(month.Assets, item => item.Asset.AssetKey == AssetKey.Equity("VGHF11"));
        Assert.All(month.Assets.Where(item => item.Asset.AssetKey == AssetKey.Fund(Cnpj.Parse("02584094000119"))), item => Assert.Null(item.Asset.AssetCode));
    }

    [Fact]
    public void What_a_portfolio_holds_does_not_depend_on_the_other_funds_of_the_list()
    {
        // The feeder owes quotas of an ETF and only gives the code. Who gives the CNPJ too is a fund that nobody follows.
        const string Feeder = "CLASSES - FIF;13.143.665/0001-04;WM OPT FEEDER I;2026-11-30";
        const string Stranger = "CLASSES - FIF;11.222.333/0001-81;ANOTHER FUND;2026-11-30";
        var month = Read(CdaExcerpt.Load()
            .AddLine("cda_fi_BLC_8", $"{Feeder};Outras operações passivas e exigibilidades;Outros;N;;;;;;1;100;;;BOVA11;;;")
            .AddLine("cda_fi_BLC_8", $"{Stranger};Ações e outros TVM cedidos em empréstimo;Fundos de Índice;N;;;;;;1;100;;;BOVA11 - ISHARES BOVA CI - BOVA11;PJ;10.406.511/0001-61;ISHARES IBOVESPA"));

        var feeder = month.Portfolios.Single(portfolio => portfolio.Fund.Cnpj.Value == CdaExcerpt.FeederFund);
        Assert.Contains(feeder.Positions, position => position.Asset.Key == AssetKey.Fund(Cnpj.Parse(CdaExcerpt.Bova11)).ToShort());
    }

    [Fact]
    public void Equal_declarations_are_counted_by_fund()
    {
        var month = Read(CdaExcerpt.Load());

        var declarations = month.Assets.Where(item => item.Asset.AssetKey == AssetKey.Fund(Cnpj.Parse("09215250000113"))).ToList();
        Assert.Equal([("BTG PACTUAL TESOURO SELIC FUNDO DE INVESTIMENTO RENDA FIXA REFERENCIADO DI", 2)], declarations.Select(item => (item.Asset.DeclaredName, item.FundCount)));
    }

    [Fact]
    public void Hidden_positions_come_from_their_own_file()
    {
        const string Header = "TP_FUNDO_CLASSE;CNPJ_FUNDO_CLASSE;DENOM_SOCIAL;DT_COMPTC;TP_APLIC;VL_VENDA_NEGOC;VL_AQUIS_NEGOC;VL_MERC_POS_FINAL;VL_CUSTO_POS_FINAL;DT_CONFID_APLIC";
        var month = Read(CdaExcerpt.Load()
            .AddLine("cda_fi_CONFID", Header)
            .AddLine("cda_fi_CONFID", "CLASSES - FIF;20.485.420/0001-12;PSO OPT MASTER;2026-11-30;Ações;0.00;0.00;1708699.61;;2027-02-28"));

        var master = Check(month, month.Portfolios.Single(portfolio => portfolio.Fund.Cnpj.Value == CdaExcerpt.MasterFund));
        Assert.Equal((1m, new DateOnly(2027, 2, 28)), (Math.Round(master.HiddenPercentage, 4), master.HiddenUntil));
    }

    [Fact]
    public void An_etf_that_hides_everything_is_only_in_the_file_of_the_hidden_positions()
    {
        const string Etf = "CLASSES FIIM;56.176.507/0001-55;INVESTO ETF MARKETVECTOR BRAZIL TREASURY 760 DAY TARGET DURATION CLASSE DE ÍNDICE - RESP LIMITADA;2026-11-30;1400010";
        var month = CdaReader.Read(
            new MemoryStream(CdaExcerpt.Load()
                .AddLine("cda_fie_CONFID", HiddenEtfHeader)
                .AddLine("cda_fie_CONFID", $"{Etf};Cotas de Fundos;;;1138149;;2027-02-28")
                .AddLine("cda_fie_CONFID", $"{Etf};Títulos Públicos;94528116;413309460;6918267586;;2027-02-28")
                .AddLine("cda_fie_CONFID", $"{Etf};Valores a pagar;;;1365398;;2027-02-28")
                .ToZip()),
            "202611",
            ListOf("56176507000155"),
            Options);

        var portfolio = Assert.Single(month.Portfolios);
        Assert.Equal((true, 6_918_040_337m), (portfolio.Fund.IsEtf, portfolio.Fund.NetAssetValue));
        var result = Check(month, portfolio);
        Assert.Equal((100m, new DateOnly(2027, 2, 28), null), (result.HiddenPercentage, result.HiddenUntil, result.RejectionReason));
    }

    [Fact]
    public void The_futures_of_an_etf_that_hides_everything_are_not_part_of_its_net_asset_value()
    {
        // The file does not say if it is the day's adjustment or the value of the contract.
        const string Etf = "CLASSES FIIM;68.800.108/0001-00;NU FTSE GLOBAL ALL CAP BRL HEDGE CLASSE DE ÍNDICE -  RESPONSABILIDADE LIMITADA;2026-11-30;1404398";
        var month = CdaReader.Read(
            new MemoryStream(CdaExcerpt.Load()
                .AddLine("cda_fie_CONFID", HiddenEtfHeader)
                .AddLine("cda_fie_CONFID", $"{Etf};Investimento no Exterior;;;108145224;;2027-02-28")
                .AddLine("cda_fie_CONFID", $"{Etf};Mercado Futuro - Posições vendidas;;;-741720;;2027-02-28")
                .ToZip()),
            "202611",
            ListOf("68800108000100"),
            Options);

        var portfolio = Assert.Single(month.Portfolios);
        Assert.Equal((108_145_224m, 100m), (portfolio.Fund.NetAssetValue, Check(month, portfolio).HiddenPercentage));
    }

    [Fact]
    public void An_etf_that_hides_everything_is_still_an_etf_inside_a_fund()
    {
        const string Name = "LETO IDEX CDI MARGEM CLASSE DE ÍNDICE -  RESPONSABILIDADE LIMITADA";
        var month = Read(CdaExcerpt.Load()
            .AddLine("cda_fie_CONFID", HiddenEtfHeader)
            .AddLine("cda_fie_CONFID", $"CLASSES FIIM;68.910.788/0001-07;{Name};2026-11-30;1400623;Debêntures;;;148076321;;2027-02-28")
            .AddLine("cda_fi_BLC_2", $"CLASSES - FIF;13.143.665/0001-04;WM OPT FEEDER I;2026-11-30;Cotas de Fundos;Fundos de Índice;S;;;;;;150000.000000;15294000.00;;;68.910.788/0001-07;;{Name}"));

        var feeder = month.Portfolios.Single(portfolio => portfolio.Fund.Cnpj.Value == CdaExcerpt.FeederFund);
        var quota = feeder.Positions.Single(position => position.Asset.Key == AssetKey.Fund(Cnpj.Parse("68910788000107")));
        Assert.Equal(AssetType.Etf, quota.Asset.Type);
    }

    [Fact]
    public void Refuses_a_file_without_an_expected_column()
    {
        var error = Assert.Throws<InvalidDataException>(() => Read(CdaExcerpt.Load().Replace("CD_SELIC", "CODIGO_SELIC")));

        Assert.Contains("CD_SELIC", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_group_of_positions_that_it_does_not_know()
    {
        // With another name, what the fund owes would enter the sum as if it were an asset.
        var error = Assert.Throws<InvalidDataException>(() => Read(CdaExcerpt.Load().Replace(";Valores a pagar;", ";Contas a pagar;")));

        Assert.Contains("Contas a pagar", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_zip_without_one_of_the_files() =>
        Assert.Throws<InvalidDataException>(() => Read(CdaExcerpt.Load().RemoveFile("cda_fi_BLC_4")));

    [Fact]
    public void Refuses_the_file_of_another_month() =>
        Assert.Throws<InvalidDataException>(() => CdaReader.Read(new MemoryStream(CdaExcerpt.Load().ToZip()), "202610", FundList, Options));

    [Theory]
    [InlineData("cda_fi_BLC_4", "Ações;Ação ordinária;N;Para negociação;;;;;100.000000;7785.00;;;VALE3;VALE        ON      NM;BRVALEACNOR0;;")]
    [InlineData("cda_fi_CONFID", "Ações;0.00;0.00;7785.00;;2027-02-28")]
    public void Refuses_positions_of_a_fund_of_the_list_that_has_no_net_asset_value(string file, string position)
    {
        // As if CVM had moved some of the funds to a file that nobody reads.
        const string Header = "TP_FUNDO_CLASSE;CNPJ_FUNDO_CLASSE;DENOM_SOCIAL;DT_COMPTC;TP_APLIC;VL_VENDA_NEGOC;VL_AQUIS_NEGOC;VL_MERC_POS_FINAL;VL_CUSTO_POS_FINAL;DT_CONFID_APLIC";
        var zip = CdaExcerpt.Load()
            .AddLine("cda_fi_CONFID", Header)
            .AddLine(file, $"CLASSES - FIF;11.222.333/0001-81;MOVED FUND;2026-11-30;{position}")
            .ToZip();

        var error = Assert.Throws<InvalidDataException>(() => CdaReader.Read(new MemoryStream(zip), "202611", ListOf("11222333000181"), Options));
        Assert.Contains("11222333000181", error.Message, StringComparison.Ordinal);
        Assert.Single(CdaReader.Read(new MemoryStream(zip), "202611", ListOf(CdaExcerpt.Ivvb11), Options).Portfolios);
    }

    [Fact]
    public void Refuses_what_is_not_a_zip()
    {
        var zip = CdaExcerpt.Load().ToZip();

        Assert.Throws<InvalidDataException>(() => CdaReader.Read(new MemoryStream("<!DOCTYPE html>"u8.ToArray()), "202611", FundList, Options));
        Assert.Throws<InvalidDataException>(() => CdaReader.Read(new MemoryStream(zip[..(zip.Length / 2)]), "202611", FundList, Options));
    }

    private static FundList ListOf(params string[] numbers) => new(numbers.ToDictionary(Cnpj.Parse, string? (_) => null));

    private static CdaMonth Read(CdaExcerpt excerpt) => CdaReader.Read(new MemoryStream(excerpt.ToZip()), "202611", FundList, Options);

    private static CheckedPortfolio Check(string cnpj)
    {
        var month = Read(CdaExcerpt.Load());
        return Check(month, month.Portfolios.Single(portfolio => portfolio.Fund.Cnpj.Value == cnpj));
    }

    private static CheckedPortfolio Check(CdaMonth month, DeclaredPortfolio portfolio) =>
        PortfolioChecker.Check(portfolio, month.SharePrices, lastNetAssetValue: 0, new ImportPortfoliosOptions());
}
