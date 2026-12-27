using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Tests.Shared;

public sealed class CnpjTests
{
    [Theory]
    [InlineData("10.406.511/0001-61", "10406511000161")]
    [InlineData("10406511000161", "10406511000161")]
    [InlineData(" 00.000.000/0001-91 ", "00000000000191")]
    [InlineData("12.ABC.345/01DE-35", "12ABC34501DE35")]
    [InlineData("12abc34501de35", "12ABC34501DE35")]
    public void Keeps_only_the_characters_that_identify(string text, string expected) =>
        Assert.Equal(expected, Cnpj.Parse(text).Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1040651100016")]
    [InlineData("104065110001611")]
    [InlineData("12ABC34501DE3A")]
    [InlineData("10,406,511/0001-61")]
    public void Refuses_what_is_not_a_cnpj(string? text)
    {
        Assert.False(Cnpj.TryParse(text, out _));
        Assert.Null(Cnpj.ParseOrNull(text));
    }

    [Fact]
    public void Two_ways_of_writing_the_same_cnpj_are_equal() =>
        Assert.Equal(Cnpj.Parse("10.406.511/0001-61"), Cnpj.Parse("10406511000161"));
}
