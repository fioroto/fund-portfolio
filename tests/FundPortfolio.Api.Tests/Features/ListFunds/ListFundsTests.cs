using FundPortfolio.Api.Tests.Infrastructure;

namespace FundPortfolio.Api.Tests.Features.ListFunds;

public sealed class ListFundsTests(SqlServer server)
{
    [Fact]
    public async Task Gives_the_funds_of_the_list_with_a_clean_cnpj()
    {
        await using var api = await ApiSystem.StartAsync(server);
        await api.Database.AddFundAsync("44.417.598/0001-94", name: "Persevera Nemesis");
        await api.Database.AddFundAsync("10406511000161", "bova11", " iShares Ibovespa ");
        await api.Database.AddFundAsync("10406511000161", "BOVA99");

        var funds = await api.ReadListAsync("/funds");

        Assert.Equal(
            [(Bodies.Bova11, "BOVA11", "iShares Ibovespa"), (Bodies.Bova11, "BOVA99", null), ("44417598000194", null, "Persevera Nemesis")],
            funds.Select(fund => ((string?)fund!["cnpj"], (string?)fund["ticker"], (string?)fund["name"])));
    }
}
