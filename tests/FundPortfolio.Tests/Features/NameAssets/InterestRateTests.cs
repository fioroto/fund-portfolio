using System.Globalization;
using FundPortfolio.Ingestion.Features.NameAssets;

namespace FundPortfolio.Tests.Features.NameAssets;

public sealed class InterestRateTests
{
    [Theory]
    [InlineData("DI1", "100", "1.4", "DI + 1,40% a.a.")]
    [InlineData("DI1", "102.9", "0", "102,9% do DI")]
    [InlineData("DI1", "110", "0.24", "110% do DI + 0,24% a.a.")]
    [InlineData("DI1", "100", null, "100% do DI")]
    [InlineData("IAP", "100", "6.5", "IPCA + 6,50% a.a.")]
    [InlineData("SEL", "100", "1.17", "Selic + 1,17% a.a.")]
    public void Says_the_index_and_what_is_paid_above_it(string index, string percentage, string? spread, string expected) =>
        Assert.Equal(expected, InterestRate.Describe(index, Number(percentage), Number(spread), fixedRate: null));

    [Fact]
    public void A_percentage_that_the_manager_wrote_twice_counts_once() =>
        Assert.Equal("102,9% do DI", InterestRate.Describe("DI1", 102.9m, 102.9m, fixedRate: null));

    [Fact]
    public void A_fixed_rate_has_no_index() => Assert.Equal("14,84% a.a.", InterestRate.Describe(indexCode: null, percentage: null, spread: null, 14.838m));

    [Theory]
    [InlineData("DI1", "100", "717", null)]
    [InlineData("DI1", "2", "0", null)]
    [InlineData("OUT", "100", "7.34", null)]
    [InlineData(null, null, null, "0")]
    [InlineData(null, null, null, "1017.5")]
    [InlineData(null, null, null, null)]
    public void Says_nothing_when_the_number_cannot_be_a_rate(string? index, string? percentage, string? spread, string? fixedRate) =>
        Assert.Null(InterestRate.Describe(index, Number(percentage), Number(spread), Number(fixedRate)));

    private static decimal? Number(string? text) => text is null ? null : decimal.Parse(text, CultureInfo.InvariantCulture);
}
