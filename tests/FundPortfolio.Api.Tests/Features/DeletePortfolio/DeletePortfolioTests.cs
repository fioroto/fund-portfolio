using System.Net;
using FundPortfolio.Api.Tests.Infrastructure;

namespace FundPortfolio.Api.Tests.Features.DeletePortfolio;

public sealed class DeletePortfolioTests(SqlServer server)
{
    [Fact]
    public async Task Removes_one_month_and_keeps_the_record_of_what_was_there()
    {
        await using var api = await ApiSystem.StartAsync(server);
        await api.SaveAsync(Bodies.Released(holdings: 2), month: Bodies.October);
        await api.SaveAsync(Bodies.Released(holdings: 2), month: Bodies.November);

        Assert.Equal(HttpStatusCode.NoContent, await DeleteAsync(api));
        Assert.Equal(HttpStatusCode.NotFound, await DeleteAsync(api));

        Assert.Equal(Bodies.October, (string?)Assert.Single(await api.ReadListAsync("/portfolios"))!["referenceDate"]);
        Assert.Equal([2], await api.Database.QueryAsync<int>("select count(*) from portfolio.Holding;"));
        Assert.Equal([4], await api.Database.QueryAsync<int>("select count(*) from portfolio.Holding for system_time all;"));
    }

    private static async Task<HttpStatusCode> DeleteAsync(ApiSystem api)
    {
        using var response = await api.Client.DeleteAsync(ApiSystem.Address(), TestContext.Current.CancellationToken);
        return response.StatusCode;
    }
}
