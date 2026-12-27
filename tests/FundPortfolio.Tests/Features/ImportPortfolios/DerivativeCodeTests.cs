using FundPortfolio.Ingestion.Features.ImportPortfolios;

namespace FundPortfolio.Tests.Features.ImportPortfolios;

public sealed class DerivativeCodeTests
{
    [Theory]
    [InlineData("DI1F28", "DI1F28")]
    [InlineData("DI1FUTF28", "DI1F28")]
    [InlineData("FUT DI1/F28", "DI1F28")]
    [InlineData("DI FUTURO BMF - 03/01/2028", "DI1F28")]
    [InlineData("WDOFF27", "WDOF27")]
    [InlineData("Mini Dolar Futuro BMF - 04/01/2027", "WDOF27")]
    [InlineData("OURO FUTURO BMF - 04/01/2027", null)]
    [InlineData("FUT DAP/Q60", "DAPQ60")]
    [InlineData("FUTURO IBRX50 - FUT BRI", null)]
    [InlineData("FUTURO", null)]
    [InlineData(null, null)]
    public void Every_spelling_of_a_future_leads_to_the_code_of_the_exchange(string? text, string? expected) =>
        Assert.Equal(expected, DerivativeCode.FindFuture(text));

    [Fact]
    public void An_option_needs_the_code_and_the_maturity()
    {
        Assert.Equal(("ABEVE154", new DateOnly(2026, 5, 15)), DerivativeCode.FindOption("ABEVE154 - 15/05/2026"));
        Assert.Equal(("ABEVE154", new DateOnly(2026, 5, 15)), DerivativeCode.FindOption("OC ABEVE154 - 15/05/2026"));
        Assert.Null(DerivativeCode.FindOption("ABEVE154"));
        Assert.Null(DerivativeCode.FindOption("ABEVE154 - 31/02/2026"));
        Assert.Null(DerivativeCode.FindOption(null));
    }
}
