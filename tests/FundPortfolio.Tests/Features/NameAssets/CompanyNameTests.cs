using FundPortfolio.Ingestion.Features.NameAssets;

namespace FundPortfolio.Tests.Features.NameAssets;

public sealed class CompanyNameTests
{
    [Theory]
    [InlineData("BRASIL ON EJ NM", "BRASIL")]
    [InlineData("PETROBRAS PN EDJ N2", "PETROBRAS")]
    [InlineData("BTGP BANCO UNT N2", "BTGP BANCO")]
    [InlineData("LILLY DRN", "LILLY")]
    [InlineData("ISHARES US FI BDR ETF", "ISHARES US FI")]
    [InlineData("AZZAS 2154 ON NM", "AZZAS 2154")]
    [InlineData("AMAZON DRN", "AMAZON")]
    [InlineData("ALLDON", null)]
    public void The_exchange_adds_the_class_and_the_market_to_the_short_name(string shareName, string? expected) =>
        Assert.Equal(expected, CompanyName.FromShareName(shareName));

    [Theory]
    [InlineData("DROGASIL SA", "RAIA DROGASIL S.A.", "RAIADROGASIL", "Raia Drogasil")]
    [InlineData("BANCO DO BRASIL S.A.", "BCO BRASIL S.A.", "BRASIL", "Banco do Brasil")]
    [InlineData("CSN MINERAÇÃO S.A.", "CSN MINERAÇÃO S.A.", "CSNMINERACAO", "CSN Mineração")]
    [InlineData("CIA SIDERURGICA NACIONAL", "CIA SIDERURGICA NACIONAL", "SID NACIONAL", "Cia Siderúrgica Nacional")]
    [InlineData("BB SEGURIDADE", "BB SEGURIDADE PARTICIPAÇÕES S.A.", "BBSEGURIDADE", "BB Seguridade")]
    [InlineData("PÃO DE AÇÚCAR", "CIA BRASILEIRA DE DISTRIBUICAO", "P.ACUCAR-CBD", "Pão de Açúcar")]
    [InlineData("C&A MODAS LTDA", "C&A Modas S.A.", "CEA MODAS", "C&A Modas")]
    [InlineData("ROMI S.A.", "ROMI S.A.", "INDS ROMI", "Romi")]
    [InlineData("PETRORECÔNCAVO S.A.", "PETRORECÔNCAVO S.A.", "PETRORECSA", "Petrorecôncavo")]
    public void Of_two_names_at_CVM_the_one_that_agrees_with_the_exchange_wins(string tradeName, string legalName, string shortName, string expected) =>
        Assert.Equal(expected, CompanyName.Choose(tradeName, legalName, shortName));

    [Theory]
    [InlineData("VAMOS LOCAÇÃO DE CAMINHÕES, MÁQUINAS E EQUIPAMENTOS S.A.", "VAMOS", "Vamos")]
    [InlineData("HAPVIDA PARTICIPAÇÕES E INVESTIMENTOS S.A.", "HAPVIDA", "Hapvida")]
    [InlineData("EZ TEC EMPREEND. E PARTICIPAÇÕES S.A.", "EZTEC", "EZ Tec")]
    public void A_long_name_stops_where_the_exchange_stops(string legalName, string shortName, string expected) =>
        Assert.Equal(expected, CompanyName.Choose(legalName, legalName, shortName));

    [Fact]
    public void While_the_short_name_changes_the_one_that_agrees_with_CVM_wins()
    {
        const string Name = "IRANI PAPEL E EMBALAGEM S.A.";

        Assert.Equal("Irani", CompanyName.Choose(Name, Name, "CELUL IRANI", "IRANI"));
        Assert.Equal("Celul Irani", CompanyName.Choose(Name, Name, "CELUL IRANI"));
    }

    [Fact]
    public void A_cut_that_leaves_fewer_than_five_letters_is_not_made() =>
        Assert.Equal("TIM Participações", CompanyName.Choose(null, "TIM PARTICIPAÇÕES S.A.", "TIM"));

    [Fact]
    public void When_no_name_at_CVM_agrees_the_one_of_the_exchange_is_used() =>
        Assert.Equal("Azul Novo", CompanyName.Choose("GOL LINHAS AEREAS", "GOL S.A.", "AZUL NOVO"));

    [Theory]
    [InlineData("LOCALIZA", "LOCALIZA RENT A CAR S.A.", "Localiza")]
    [InlineData("PRIO FORTE", "PRIO FORTE S.A.", "Prio Forte")]
    [InlineData("NOME ANTIGO", "BRK AMBIENTAL PARTICIPAÇÕES S.A.", "BRK Ambiental Participações")]
    [InlineData(null, "AEGEA SANEAMENTO E PARTICIPAÇÕES S.A.", "Aegea Saneamento e Participações")]
    public void Without_shares_the_trade_name_is_used_only_if_it_shortens_the_legal_one(string? tradeName, string legalName, string expected) =>
        Assert.Equal(expected, CompanyName.Choose(tradeName, legalName));

    [Theory]
    [InlineData("BCO DAYCOVAL S/A", "BANCO DAYCOVAL")]
    [InlineData("OI S.A. - EM RECUPERAÇÃO JUDICIAL", "OI")]
    [InlineData("BANCO INBURSA S", "BANCO INBURSA")]
    [InlineData("COSAN S.A.1", "COSAN")]
    [InlineData("NOVA TRANSPORTADORA DO SUDESTE S/A - NTS", "NOVA TRANSPORTADORA DO SUDESTE")]
    [InlineData("RANDON S.A. IMPLEMENTOS E PARTICIPAÇÕES", "RANDON")]
    [InlineData("S A USINA CORURIPE ACUCAR E ALCOOL", "USINA CORURIPE ACUCAR E ALCOOL")]
    [InlineData("DELGA INDUSTRIA E COMERCIO LTDA", "DELGA INDUSTRIA E COMERCIO")]
    [InlineData("P.ACUCAR-CBD", "P.ACUCAR-CBD")]
    public void Drops_what_the_company_is_in_law(string name, string expected) => Assert.Equal(expected, CompanyName.WithoutLegalForm(name));

    [Fact]
    public void Two_spellings_of_a_name_have_the_same_key() =>
        Assert.Equal(CompanyName.ToKey("CIA. SANEAMENTO BÁSICO S.A."), CompanyName.ToKey("Companhia Saneamento Basico S/A"));
}
