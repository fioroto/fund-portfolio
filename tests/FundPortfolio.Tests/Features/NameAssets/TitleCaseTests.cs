using FundPortfolio.Ingestion.Features.NameAssets;

namespace FundPortfolio.Tests.Features.NameAssets;

public sealed class TitleCaseTests
{
    [Theory]
    [InlineData("BANCO DO BRASIL", "Banco do Brasil")]
    [InlineData("REDE D'OR SÃO LUIZ", "Rede D'Or São Luiz")]
    [InlineData("TRACK & FIELD CO", "Track & Field Co")]
    [InlineData("AMAZON.COM INC", "Amazon.com Inc")]
    [InlineData("AEGEA SANEAMENTO E PARTICIPAÇÕES", "Aegea Saneamento e Participações")]
    public void Writes_names_the_way_people_do(string text, string expected) => Assert.Equal(expected, TitleCase.Apply(text));

    [Theory]
    [InlineData("CSN MINERAÇÃO", "CSN Mineração")]
    [InlineData("EDP ENERGIAS DO BRASIL", "EDP Energias do Brasil")]
    [InlineData("IRB - BRASIL RESSEGUROS", "IRB - Brasil Resseguros")]
    [InlineData("AZZAS 2154", "Azzas 2154")]
    [InlineData("3R PETROLEUM", "3R Petroleum")]
    [InlineData("KINEA IPCA ABSOLUTO II", "Kinea IPCA Absoluto II")]
    [InlineData("CIA DE GAS DO CEARÁ", "Cia de Gas do Ceará")]
    public void Keeps_acronyms_codes_and_roman_numerals_in_capitals(string text, string expected) => Assert.Equal(expected, TitleCase.Apply(text));

    [Theory]
    [InlineData("ISHARES MSCI CHINA ETF", "iShares MSCI China ETF")]
    [InlineData("VANECK SEMICONDUCTOR ETF", "VanEck Semiconductor ETF")]
    [InlineData("KRANESHARES CSI CHINA INTERNET ETF", "KraneShares CSI China Internet ETF")]
    public void Knows_how_the_brands_of_funds_are_written(string text, string expected) => Assert.Equal(expected, TitleCase.Apply(text));

    [Theory]
    [InlineData("LOCALIZA RENT A CAR", "Localiza Rent a Car")]
    [InlineData("NU HOLDINGS LTD - CLASS A", "Nu Holdings Ltd - Class A")]
    [InlineData("BRADESPAR A", "Bradespar A")]
    public void Tells_the_article_from_the_letter_of_a_class(string text, string expected) => Assert.Equal(expected, TitleCase.Apply(text));

    [Theory]
    [InlineData("CIA SIDERURGICA NACIONAL", "Cia Siderúrgica Nacional")]
    [InlineData("CEMIG GERACAO E TRANSMISSAO", "Cemig Geração e Transmissão")]
    [InlineData("ALVORADA PARTICIPACOES", "Alvorada Participações")]
    [InlineData("CAIXA ECONOMICA FEDERAL", "Caixa Econômica Federal")]
    [InlineData("BANK OF AMERICA", "Bank of America")]
    public void Puts_back_the_accents_that_the_file_lost(string text, string expected) => Assert.Equal(expected, TitleCase.Apply(text));
}
