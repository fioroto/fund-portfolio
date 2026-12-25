using FundPortfolio.Ingestion.Features.NameAssets;

namespace FundPortfolio.Tests.Features.NameAssets;

public sealed class FreeTextTests
{
    [Theory]
    [InlineData("9PSA C - PARSAN S.A - 9PSA C", "Parsan")]
    [InlineData("AÇÕES - BRAVEO S.A.", "Braveo")]
    [InlineData("A es - BRAVEO S.A.", "Braveo")]
    [InlineData("BORNLOGIC A ES", "Bornlogic")]
    [InlineData("CRIPTOATIVOS", "Criptoativos")]
    [InlineData("EQC016870697C5117475", "EQC016870697C5117475")]
    public void Takes_the_name_out_of_what_the_manager_typed(string text, string expected) => Assert.Equal(expected, FreeText.ToName(text));

    [Fact]
    public void Finds_the_date_in_the_text()
    {
        Assert.Equal(new DateOnly(2037, 12, 15), FreeText.FindDate("DEBENTURES / ISIN: BRLIGTDBS0L2 / 15/12/2037"));
        Assert.Null(FreeText.FindDate("TERM3/BPAN/160217/230226/59285411000113"));
        Assert.Null(FreeText.FindDate(text: null));
    }
}
