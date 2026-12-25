using FundPortfolio.Ingestion.Features.NameAssets;

namespace FundPortfolio.Tests.Features.NameAssets;

public sealed class FundNameTests
{
    [Theory]
    [InlineData("ISHARES IBOVESPA CLASSE DE ÍNDICE - RESPONSABILIDADE LIMITADA", "iShares Ibovespa")]
    [InlineData("IT NOW IFNC FUNDO DE ÍNDICE", "It Now IFNC")]
    [InlineData("INDEX S&P 500 FUTURES USD-BRLCLASSE DE ÍNDICE - RESPONSABILIDADE LIMITADA", "Index S&P 500 Futures USD-BRL")]
    [InlineData("FUNDO DE INVESTIMENTO EM DIREITOS CREDITÓRIOS DA INDÚSTRIA EXODUS INSTITUCIONAL RESPONS. LIMITADA", "Indústria Exodus Institucional")]
    [InlineData("KANOA CAPITAL I FUNDO DE INVESTIMENTO EM PARTICIPAÇÕES MULTIESTRATÉGIA - RESPONSABILIDADE LIMITAD", "Kanoa Capital I Multiestratégia")]
    [InlineData("PLANNER REDWOOD FUNDO DE INVESTIMENTO RENDA FIXA LONGO PRAZO RESPOSABILIDADE LIMITADA", "Planner Redwood Renda Fixa Longo Prazo")]
    [InlineData("DEVLET FIDC MULTISSETORIAL DE RESPONSABILIDADE ILIMITADA", "Devlet Multissetorial")]
    [InlineData("IRRIGA BRASIL FUNDO DE INVESTIMENTO NAS CADEIAS PRODUTIVAS AGROINDUSTRIAIS (FIAGRO) - RESPONSABILIDA", "Irriga Brasil")]
    [InlineData("INTER INFRA MASTER FIF INCENTIV DE INVESTIMENTO EM INFRA RENDA FIXA CRÉD PRIV RESP LIMITADA", "Inter Infra Master Infra Renda Fixa Créd Priv")]
    [InlineData("ARX BLANC FI FINANCEIRO RENDA FIXA INVESTIMENTO EM INFRAESTRUTURA - RESPONSABILIDADE LIMITADA", "ARX Blanc Renda Fixa Infraestrutura")]
    [InlineData("CLASSE A DA INVESTO ETF SOLACTIVE GOLD SPOT INDEX DE FUNDO DE ÍNDICE", "Investo ETF Solactive Gold Spot Index")]
    [InlineData("KINEA RENDIMENTOS IMOBILIÁRIOS FUNDO DE INVESTIMENTO IMOBILIÁRIO - RESPONSABILIDADE LIMITADA", "Kinea Rendimentos Imobiliários")]
    [InlineData("3 ILHAS MASTER FUNDO DE INVESTIMENTO EM AÇÕES", "3 Ilhas Master Ações")]
    [InlineData("ARX DENALI FUNDO DE INVESTIMENTO FINANCEIRO RENDA FIXA CRÉDITO PRIVADO", "ARX Denali Renda Fixa Crédito Privado")]
    public void Drops_what_the_law_calls_a_fund(string name, string expected) => Assert.Equal(expected, FundName.WithoutLegalPart(name));

    [Fact]
    public void Keeps_what_tells_one_fund_from_another() =>
        Assert.NotEqual(
            FundName.WithoutLegalPart("BNY MELLON ARX LIQUIDEZ FUNDO DE INVESTIMENTO EM COTAS DE FUNDOS DE INVESTIMENTO RENDA FIXA III"),
            FundName.WithoutLegalPart("BNY MELLON ARX LIQUIDEZ FUNDO DE INVESTIMENTO EM COTAS DE FUNDOS DE INVESTIMENTO RENDA FIXA IV"));

    [Fact]
    public void A_name_that_is_only_legal_words_stays_whole() =>
        Assert.Equal("Fundo de Investimento", FundName.WithoutLegalPart("FUNDO DE INVESTIMENTO"));
}
