using FundPortfolio.Ingestion.Features.NameAssets;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Features.NameAssets;

public sealed class AssetNameBuilderTests
{
    private static readonly DateOnly November = new(2026, 11, 30);
    private static readonly Cnpj Petrobras = Cnpj.Parse("33000167000101");
    private static readonly Cnpj Localiza = Cnpj.Parse("16670085000155");
    private static readonly Cnpj BtgPactual = Cnpj.Parse("30306294000145");
    private static readonly Cnpj Exchange = Cnpj.Parse("09346601000125");
    private static readonly Cnpj IbovespaEtf = Cnpj.Parse("10406511000161");
    private static readonly Cnpj MasterFund = Cnpj.Parse("20485420000112");
    private static readonly Cnpj ReceivablesFund = Cnpj.Parse("25382606000160");

    private static readonly CompanyCode[] Companies =
    [
        new("PETR", Petrobras, "PETROBRAS", "PETROLEO BRASILEIRO S.A. PETROBRAS", "Petróleo e Gás", IsDeclared: true),
        new("RENT", Localiza, "LOCALIZA", "LOCALIZA RENT A CAR S.A.", "Serviços Transporte e Logística", IsDeclared: true),
        new("BPAC", BtgPactual, "BANCO BTG PACTUAL S.A.", "BANCO BTG PACTUAL S.A.", "Bancos", IsDeclared: false),
        new("B3SA", Exchange, "B3", "B3 S.A. - BRASIL, BOLSA, BALCÃO", "Bolsas de Valores", IsDeclared: true),
    ];

    private static readonly KnownFund[] Funds =
    [
        new(IbovespaEtf, Ticker: null, ListedName: null, "ISHARES IBOVESPA CLASSE DE ÍNDICE - RESPONSABILIDADE LIMITADA", IsEtf: true),
        new(MasterFund, Ticker: null, "Nome da Lista", "FUNDO MASTER DE INVESTIMENTO EM AÇÕES", IsEtf: false),
    ];

    /// <summary>The exchange calls the company by its trade name, which CVM has too.</summary>
    private static readonly Declaration PetrobrasShare =
        Say(AssetKey.Equity("PETR4"), AssetType.Stock, "PETR4", "PETROBRAS PN EDJ N2", funds: 100) with { Isin = "BRPETRACNPR6" };

    [Theory]
    [InlineData("PETR4", "PETROBRAS PN EDJ N2", "Petrobras", "PETR4, ação preferencial", "Petróleo e Gás")]
    [InlineData("PETR3", null, "Petrobras", "PETR3, ação ordinária", "Petróleo e Gás")]
    [InlineData("BPAC11", "BTGP BANCO UNT N2", "Banco BTG Pactual", "BPAC11, unit", "Bancos")]
    [InlineData("PETR12", null, "Petrobras", "PETR12, direito de subscrição", null)]
    [InlineData("PETR9", null, "Petrobras", "PETR9, recibo de subscrição", null)]
    [InlineData("HERT3", "HERTZ ON NM", "Hertz", "HERT3, ação ordinária", null)]
    [InlineData("HERT3", null, "HERT3", "HERT3, ação ordinária", null)]
    public void A_share_has_the_name_of_its_company_and_the_code_says_the_class(string code, string? shareName, string name, string description, string? sector)
    {
        // Every one of them is filed as a common share.
        var asset = Build(Say(AssetKey.Equity(code), AssetType.Stock, code, shareName) with { Isin = "BRXXXXACNOR0" });

        Assert.Equal((name, description, sector), (asset.AssetName, asset.AssetDescription, asset.Sector));
        Assert.Equal(code, asset.AssetCode);
    }

    [Theory]
    [InlineData("LILY34", "LILLY DRN", "Lilly", "LILY34, BDR")]
    [InlineData("BIVB39", "CORE SP 500 DRN", "Core SP 500", "BIVB39, BDR de ETF")]
    public void A_BDR_has_the_short_name_of_the_exchange(string code, string shareName, string name, string description)
    {
        var asset = Build(Say(AssetKey.Equity(code), AssetType.Bdr, code, shareName) with { Isin = "BRXXXXBDR001" });

        Assert.Equal((name, description, name, null), (asset.AssetName, asset.AssetDescription, asset.Issuer, asset.Sector));
    }

    [Fact]
    public void A_share_without_code_still_finds_its_company()
    {
        var byCnpj = Say(AssetKey.Create("EQUITY", "PETR DIR ORD"), AssetType.SubscriptionRight, null, "PETR DIR ORD") with { IssuerCnpj = Petrobras };
        var byName = Say(AssetKey.Create("EQUITY", "LOCALIZA RENT A CAR"), AssetType.Stock, null, "LOCALIZA RENT A CAR");
        var unlisted = Say(AssetKey.Create("EQUITY", "9CENTRA"), AssetType.Stock, null, "9CENTRA - CENTRA MOVEIS S/A - 9CENTRA");

        Assert.Equal("Petrobras / PETR DIR ORD, direito ou recibo de subscrição / Petrobras", Text(Build(byCnpj)));
        Assert.Equal("Localiza / LOCALIZA RENT A CAR, ação sem código / Localiza", Text(Build(byName)));
        Assert.Equal("Centra Moveis / Ação sem código / ", Text(Build(unlisted)));
    }

    [Fact]
    public void A_short_position_has_the_name_of_the_asset_and_says_that_it_is_short()
    {
        var asset = Build(AssetKey.Equity("PETR4").ToShort(), Say(AssetKey.Equity("PETR4"), AssetType.Stock, "PETR4"));

        Assert.Equal("Petrobras / PETR4, ação preferencial, posição vendida / Petrobras", Text(asset));
        Assert.Equal("SHORT|EQUITY|PETR4", asset.AssetKey.Value);
    }

    [Fact]
    public void A_quota_has_the_name_of_the_fund_without_the_legal_part()
    {
        var etf = Build(Say(AssetKey.Fund(IbovespaEtf), AssetType.Etf, "BOVA11", "BOVA"));
        var receivables = Build(Say(AssetKey.Fund(ReceivablesFund), AssetType.Fund, null, "SOLAR FUNDO DE INVESTIMENTO EM DIREITOS CREDITÓRIOS"));

        Assert.Equal(("iShares Ibovespa", "BOVA11, ETF", AssetType.Etf, IbovespaEtf), (etf.AssetName, etf.AssetDescription, etf.AssetType, etf.HeldFundCnpj));
        Assert.Equal(("Solar", "Cota de FIDC", AssetType.Fund, ReceivablesFund), (receivables.AssetName, receivables.AssetDescription, receivables.AssetType, receivables.HeldFundCnpj));
    }

    [Fact]
    public void The_name_in_the_list_wins_over_the_one_at_CVM() =>
        Assert.Equal("Nome da Lista", Build(Say(AssetKey.Fund(MasterFund), AssetType.Fund, null, "OUTRO NOME")).AssetName);

    [Fact]
    public void An_ETF_filed_without_CNPJ_is_found_by_the_ticker()
    {
        var other = Say(AssetKey.Fund(IbovespaEtf), AssetType.Etf, "BOVA11");

        var asset = Build(AssetKey.Equity("BOVA11"), other, Say(AssetKey.Equity("BOVA11"), AssetType.Etf, "BOVA11"));

        Assert.Equal(("iShares Ibovespa", IbovespaEtf), (asset.AssetName, asset.HeldFundCnpj));
    }

    [Fact]
    public void A_foreign_ticker_takes_the_name_that_the_other_funds_give_to_it()
    {
        var key = AssetKey.Foreign("MCHI");

        var asset = Build(
            key,
            Say(key, AssetType.Foreign, "MCHI", "9000105", funds: 50),
            Say(key, AssetType.Foreign, "MCHI", "ISHARES MSCI AC FE EX-JAPAN", funds: 20),
            Say(key, AssetType.Foreign, "MCHI", "ISHARES MSCI CHINA ETF", funds: 5));

        Assert.Equal("iShares MSCI China ETF / MCHI, ETF no exterior / ", Text(asset));
    }

    [Fact]
    public void A_foreign_future_has_the_code_and_the_maturity()
    {
        var key = AssetKey.Create("FOREIGN", "TY/Z6", null, "2026-12-21");

        var asset = Build(Say(key, AssetType.Foreign, null) with { SecurityType = "Contrato Futuro" });

        Assert.Equal("TY/Z6 / Futuro no exterior, vence em 21/12/2026 / ", Text(asset));
    }

    [Fact]
    public void A_number_that_was_beside_a_ticker_is_the_asset_of_the_ticker()
    {
        var numbered = AssetKey.Create("FOREIGN", "9000170", "SPDR SP BIOTECH ETF");
        var ticker = AssetKey.Foreign("NLR");

        var asset = BuildNumbered(
            [new NumberedAsset(numbered, ticker)],
            Say(numbered, AssetType.Foreign, null, "SPDR SP BIOTECH ETF", funds: 2),
            Say(ticker, AssetType.Foreign, "NLR", "9000170", funds: 10),
            Say(ticker, AssetType.Foreign, "NLR", "VANECK URANIUM NUCLEAR ETF"));

        Assert.Equal("VanEck Uranium Nuclear ETF / NLR, ETF no exterior / ", Text(asset));
        Assert.Equal((numbered, "NLR"), (asset.AssetKey, asset.AssetCode));
    }

    [Fact]
    public void A_number_that_was_beside_two_tickers_keeps_the_name_in_the_line()
    {
        var numbered = AssetKey.Create("FOREIGN", "9000132", "VANGUARD TOTAL BOND");

        var asset = BuildNumbered(
            [new NumberedAsset(numbered, AssetKey.Foreign("QQQ")), new NumberedAsset(numbered, AssetKey.Foreign("IBIT"))],
            Say(numbered, AssetType.Foreign, null, "VANGUARD TOTAL BOND"),
            Say(AssetKey.Foreign("QQQ"), AssetType.Foreign, "QQQ", "INVESCO QQQ TRUST"),
            Say(AssetKey.Foreign("IBIT"), AssetType.Foreign, "IBIT", "ISHARES BITCOIN TRUST"));

        Assert.Equal("Vanguard Total Bond / ETF no exterior / ", Text(asset));
    }

    [Theory]
    [InlineData("Ação ordinária", "82", "3VINHIGH - VINLAND MACRO HIGH - 3VINHIGH", "Vinland Macro High", "Ação no exterior")]
    [InlineData("Fundos Offshore", null, "*** A Definir ***", "Fundo no exterior", "Nome não informado")]
    [InlineData("Fundos Offshore", "HOTEL LISBOA", "*** A Definir ***", "Hotel Lisboa", "Fundo no exterior")]
    [InlineData("Outros", "HYPE USD DFI", "*** A Definir ***", "Hype USD", "Ativo no exterior")]
    [InlineData("Outros", "ONDO USD C20", "CRIPTO", "Ondo USD", "Ativo no exterior")]
    [InlineData("Outros", "BTC USD C20", "BTC USD C20", "BTC USD", "Ativo no exterior")]
    [InlineData("Outros", "METRIX USD 2", "*** A Definir ***", "Metrix USD 2", "Ativo no exterior")]
    [InlineData("Outros", "OUTROS_124", null, "Ativo no exterior", "Nome não informado")]
    [InlineData("Outros", "82", "BROKERNAMECU", "Ativo no exterior", "Nome não informado")]
    [InlineData("Ação ordinária", "1", "WALT DISNEY CO/THE", "Walt Disney Co", "Ação no exterior")]
    [InlineData("Título da Dívida Externa", null, "GLOBAL 2034", "Global 2034", "Título no exterior")]
    [InlineData("Outros", null, "NEOS NASDAQ-100? HIGH INCOME ETF", "NEOS Nasdaq-100 High Income ETF", "ETF no exterior")]
    [InlineData("Outros", null, "HBAR ? HEDERA", "Hbar - Hedera", "Ativo no exterior")]
    public void A_foreign_asset_without_ticker_has_the_name_in_the_line_or_else_the_code(
        string securityType, string? code, string? text, string name, string description)
    {
        var asset = Build(Say(AssetKey.Create("FOREIGN", code, text), AssetType.Foreign, null, text) with { SecurityType = securityType });

        Assert.Equal((name, description), (asset.AssetName, asset.AssetDescription));
    }

    [Theory]
    [InlineData("210100", "Tesouro Selic 01/09/2028", "LFT")]
    [InlineData("760199", "Tesouro IPCA+ com juros semestrais 01/09/2028", "NTN-B")]
    [InlineData("770199", "Nome Oficial 01/09/2028", "Título público")]
    public void A_bond_has_the_name_that_the_Treasury_uses_and_the_whole_maturity(string code, string name, string description)
    {
        var maturity = new DateOnly(2028, 9, 1);

        var asset = Build(Say(AssetKey.Bond(code, maturity), AssetType.GovernmentBond, code, "NOME OFICIAL") with { Isin = "BRSTNCLF1RI1" });

        Assert.Equal($"{name} / {description} / Tesouro Nacional", Text(asset));
        Assert.Equal((maturity, "BRSTNCLF1RI1"), (asset.MaturityDate, asset.Isin));
    }

    [Fact]
    public void A_debenture_has_the_name_of_its_issuer_or_else_the_code()
    {
        var maturity = new DateOnly(2033, 8, 11);
        var unknown = Say(AssetKey.Create("DEBENTURE", "DEB"), AssetType.Debenture, null, "DEB");

        Assert.Equal(
            "Debênture Localiza / RENTA5, vence em 11/08/2033 / Localiza",
            Text(Build(Say(AssetKey.Debenture("RENTA5"), AssetType.Debenture, "RENTA5", "DEB") with { MaturityDate = maturity })));
        Assert.Equal(
            "Debênture BTGH18 / Vence em 11/08/2033 / ",
            Text(Build(Say(AssetKey.Debenture("BTGH18"), AssetType.Debenture, "BTGH18", "DEB") with { MaturityDate = maturity })));
        Assert.Equal("Debênture não identificada /  / ", Text(Build(unknown)));
    }

    [Theory]
    [InlineData("CDB/ RDB", "BANCO BTG PACTUAL S A", "CDB Banco BTG Pactual")]
    [InlineData("Letra Financeira", "BCO DAYCOVAL S/A", "Letra Financeira Banco Daycoval")]
    [InlineData("Outros", "BCO DAYCOVAL S/A", "Título bancário Banco Daycoval")]
    public void A_deposit_says_what_it_is_and_who_owes_the_money(string securityType, string issuer, string name)
    {
        var asset = Build(Say(AssetKey.Create("DEPOSIT", securityType), AssetType.BankDeposit, null) with
        {
            SecurityType = securityType,
            IssuerName = issuer,
            IndexCode = "DI1",
            IndexPercentage = 100,
            Spread = 0.49m,
            MaturityDate = new DateOnly(2027, 11, 11),
        });

        Assert.Equal((name, "DI + 0,49% a.a., vence em 11/11/2027"), (asset.AssetName, asset.AssetDescription));
    }

    [Theory]
    [InlineData("PETRI407", null, "Opção de compra Petrobras", "PETRI407, vence em 18/09/2026")]
    [InlineData("BOVAK205", null, "Opção de compra iShares Ibovespa", "BOVAK205, vence em 18/09/2026")]
    [InlineData("IBOVQ150", null, "Opção de compra Ibovespa", "IBOVQ150, vence em 18/09/2026")]
    [InlineData("82", null, "Opção de compra 82", "Vence em 18/09/2026")]
    [InlineData(null, "CPMCQV85 QV85", "Opção de compra Copom", "CPMCQV85 QV85, vence em 18/09/2026")]
    [InlineData(null, "Opção s/disp./Índice - IDIOPDJVF2", "Opção de compra IDI", "IDIOPDJVF2, vence em 18/09/2026")]
    [InlineData(null, "PETROLEO BRASILEIRO S.A. PETR", "Opção de compra Petrobras", "Vence em 18/09/2026")]
    public void An_option_has_the_name_of_what_it_is_about(string? code, string? text, string name, string description)
    {
        var maturity = new DateOnly(2026, 9, 18);
        var option = Say(AssetKey.Create("OPTION", code ?? text, AssetKey.Text(maturity)), AssetType.Option, code, text) with { SecurityType = "Opção de compra" };

        var asset = Build(option.AssetKey, option, Say(AssetKey.Fund(IbovespaEtf), AssetType.Etf, "BOVA11"));

        Assert.Equal((name, description, maturity), (asset.AssetName, asset.AssetDescription, asset.MaturityDate));
    }

    [Theory]
    [InlineData("DI1F28", null, "Futuro de DI", "DI1F28, vence em janeiro de 2028")]
    [InlineData("PETRPZ26", null, "Futuro de Petrobras", "PETRPZ26, vence em dezembro de 2026")]
    [InlineData("XYZH27", null, "Futuro XYZH27", "Vence em março de 2027")]
    [InlineData("WINZ2026", null, "Futuro WINZ2026", null)]
    [InlineData("DI", null, "Futuro DI", null)]
    [InlineData("82", "Futuro / Ibovespa - FUT IND", "Futuro de Ibovespa", null)]
    [InlineData(null, "Futuro / Ibovespa - FUT IND", "Futuro de Ibovespa", null)]
    [InlineData(null, "Futuro IBRX50 - FUT BRI", "Futuro de IBrX-50", null)]
    [InlineData(null, null, "Futuro não identificado", null)]
    public void A_future_says_what_it_is_about_and_when_it_matures(string? code, string? text, string name, string? description)
    {
        var asset = Build(Say(AssetKey.Create("FUTURE", code ?? text), AssetType.Future, code, text));

        Assert.Equal((name, description), (asset.AssetName, asset.AssetDescription));
    }

    [Theory]
    [InlineData("TERM3/PETR/281108/130726/33000167000101", "Termo Petrobras")]
    [InlineData("LFT REF / COD SELIC: 210100 / ISIN: BRSTNCLF1RW2 / 01/06/2031", "Termo Tesouro Selic 01/06/2031")]
    [InlineData("VENDA A TERMO A RECEBER - LOCALIZA RENT A CAR - RENTA5", "Termo Localiza")]
    [InlineData("PETROBRAS PN N2", "Termo Petrobras")]
    [InlineData("COMPRA A TERMO", "Termo B3")]
    public void A_forward_is_about_what_its_text_names_and_the_exchange_comes_last(string text, string name) =>
        Assert.Equal(name, Build(Say(AssetKey.Create("FORWARD", text), AssetType.Forward, null, text) with { IssuerCnpj = Exchange }).AssetName);

    [Fact]
    public void A_forward_whose_code_names_nothing_shows_the_code() =>
        Assert.Equal("Termo 82", Build(Say(AssetKey.Create("FORWARD", "82"), AssetType.Forward, "82")).AssetName);

    [Theory]
    [InlineData("DI1 X DOL", "Swap DI x dólar")]
    [InlineData("999 X 999", "Swap")]
    [InlineData(null, "Swap")]
    public void A_swap_says_its_two_sides(string? text, string name) =>
        Assert.Equal(name, Build(Say(AssetKey.Create("SWAP", text), AssetType.Swap, null, text)).AssetName);

    [Theory]
    [InlineData("DEBENTURE", true, "Debênture Petrobras", "Outros ativos")]
    [InlineData("CCEPX/CORURIPE/290825", true, "Ccepx/Coruripe/290825", "Petrobras")]
    [InlineData("HYPERLIQUID", false, "Hyperliquid", "Outros ativos")]
    [InlineData(null, true, "Petrobras", "Outros ativos")]
    [InlineData(null, false, "Não identificado", "Outros ativos")]
    public void What_is_filed_as_other_keeps_its_text_and_shows_the_issuer(string? text, bool hasIssuer, string name, string description)
    {
        var asset = Build(Say(AssetKey.Create("OTHER", text), AssetType.Other, null, text) with { IssuerCnpj = hasIssuer ? Petrobras : null });

        Assert.Equal((name, description), (asset.AssetName, asset.AssetDescription));
    }

    /// <summary>Seven ETFs have all of their money in a line that says 82, and another has 66 debentures without code or issuer.</summary>
    [Theory]
    [InlineData(nameof(AssetType.Stock), "Não identificado")]
    [InlineData(nameof(AssetType.Fund), "Fundo não identificado")]
    [InlineData(nameof(AssetType.Foreign), "Ativo no exterior")]
    [InlineData(nameof(AssetType.Debenture), "Debênture não identificada")]
    [InlineData(nameof(AssetType.BankDeposit), "Título bancário")]
    [InlineData(nameof(AssetType.PrivateCredit), "Título de crédito")]
    [InlineData(nameof(AssetType.Option), "Opção")]
    [InlineData(nameof(AssetType.Future), "Futuro não identificado")]
    [InlineData(nameof(AssetType.Forward), "Operação a termo")]
    [InlineData(nameof(AssetType.Swap), "Swap")]
    [InlineData(nameof(AssetType.Other), "Não identificado")]
    public void An_asset_is_not_identified_when_the_file_says_neither_its_name_nor_its_issuer(string type, string name)
    {
        var unknown = Say(AssetKey.Create("UNKNOWN", "82"), Enum.Parse<AssetType>(type), code: null);

        var asset = Build(unknown);

        Assert.Equal((name, false), (asset.AssetName, asset.IsIdentified));
        Assert.True(Build(unknown with { DeclaredName = "PETROBRAS", IssuerCnpj = Petrobras }).IsIdentified);
    }

    [Fact]
    public void Cash_and_repos_have_a_single_line_in_every_fund() => Assert.Equal(
        ["Operação compromissada", "Caixa", "Valores a receber", "Valores a pagar", "Outras obrigações", "Caixa e valores a liquidar"],
        new[] { AssetKey.Repo, AssetKey.Cash, AssetKey.Receivable, AssetKey.Payable, AssetKey.OtherLiability, AssetKey.NetCash }
            .Select(key => Build(key).AssetName));

    [Fact]
    public void An_asset_that_nobody_declares_any_more_keeps_the_name_it_has()
    {
        var key = AssetKey.Equity("PETR4");

        Assert.Empty(AssetNameBuilder.Build(new NamingInput([new HeldAsset(key, HasName: true)], [], Companies, Funds)));
        Assert.Single(AssetNameBuilder.Build(new NamingInput([new HeldAsset(key, HasName: false)], [], Companies, Funds)));
    }

    private static NamedAsset Build(Declaration declaration) => Build(declaration.AssetKey, declaration);

    private static NamedAsset Build(AssetKey key, params Declaration[] declarations) =>
        Assert.Single(AssetNameBuilder.Build(new NamingInput([new HeldAsset(key, HasName: false)], [PetrobrasShare, .. declarations], Companies, Funds)));

    private static NamedAsset BuildNumbered(NumberedAsset[] numberedAssets, params Declaration[] declarations) =>
        Assert.Single(AssetNameBuilder.Build(
            new NamingInput([new HeldAsset(numberedAssets[0].AssetKey, HasName: true)], declarations, Companies, Funds) { NumberedAssets = numberedAssets }));

    private static Declaration Say(AssetKey key, AssetType type, string? code, string? text = null, int funds = 1) =>
        new(key, type, null, code, null, text, null, null, null, null, null, null, null, null, November, funds);

    private static string Text(NamedAsset asset) => $"{asset.AssetName} / {asset.AssetDescription} / {asset.Issuer}";
}
