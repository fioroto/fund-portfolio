using System.Net;
using Dapper;
using FundPortfolio.Api.Tests.Infrastructure;
using Microsoft.Data.SqlClient;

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

    [Fact]
    public async Task Waits_for_who_is_saving_the_same_month()
    {
        await using var api = await ApiSystem.StartAsync(server);
        await api.SaveAsync(Bodies.Released(holdings: 2));
        await using var other = new SqlConnection(api.Database.ConnectionString);
        await other.OpenAsync(TestContext.Current.CancellationToken);
        await using var change = await other.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await other.ExecuteAsync("update portfolio.Portfolio set FundName = 'Another name';", transaction: change);

        var removal = DeleteAsync(api);
        while (!removal.IsCompleted && !await IsAnyoneWaitingAsync(api))
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        // If the removal had begun by the assets, each one would now be waiting for the other.
        await other.ExecuteAsync("update portfolio.Holding set AssetName = 'Another name';", transaction: change);
        await change.CommitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, await removal);
        Assert.Empty(await api.Database.QueryAsync<int>("select 1 from portfolio.Portfolio;"));
    }

    private static async Task<bool> IsAnyoneWaitingAsync(ApiSystem api) =>
        await api.Database.QueryAsync<int>("select 1 from sys.dm_exec_requests where database_id = db_id() and blocking_session_id <> 0;") is not [];

    private static async Task<HttpStatusCode> DeleteAsync(ApiSystem api)
    {
        using var response = await api.Client.DeleteAsync(ApiSystem.Address(), TestContext.Current.CancellationToken);
        return response.StatusCode;
    }
}
