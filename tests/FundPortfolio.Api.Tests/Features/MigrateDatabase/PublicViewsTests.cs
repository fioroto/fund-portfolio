using FundPortfolio.Api.Tests.Infrastructure;

namespace FundPortfolio.Api.Tests.Features.MigrateDatabase;

/// <summary>What the screen reads, described in docs/view-contract.md.</summary>
public sealed class PublicViewsTests(SqlServer server)
{
    private const string September = "2026-09-30";
    private const string Persevera = "44417598000194";

    [Fact]
    public async Task Show_the_newest_released_portfolio_in_the_order_that_it_came()
    {
        await using var api = await StartWithFundAsync();
        await api.SaveAsync(Bodies.Released("October", holdings: 4), month: Bodies.October);
        await api.SaveAsync(Bodies.Released("November", holdings: 11), month: Bodies.November);

        Assert.Equal(
            [("BOVA11", "iShares Ibovespa", Day(Bodies.November), 8283122873.20m, 11, "Holdings")],
            await ReadAsync<(string?, string?, DateTime, decimal, int, string)>(
                api, "select Ticker, FundName, ReferenceDate, NetAssetValue, AssetCount, Presentation from pub.vw_CurrentPortfolio;"));
        Assert.Equal(
            [.. Enumerable.Range(1, 11).Select(order => (Day(Bodies.November), $"November {order}"))],
            await ReadAsync<(DateTime, string)>(api, "select ReferenceDate, AssetName from pub.vw_LookThroughHolding order by SortOrder;"));
        Assert.Equal([("Open", Day(Bodies.November), null)], await ReadCoverageAsync(api));
    }

    [Theory]
    [InlineData("Hidden")]
    [InlineData("Rejected")]
    [InlineData("NotDelivered")]
    public async Task A_blocked_month_leaves_the_last_released_one_on_the_screen(string reason)
    {
        await using var api = await StartWithFundAsync();
        await api.SaveAsync(Bodies.Released("October", holdings: 1), month: Bodies.October);
        await api.SaveAsync(Bodies.Blocked(reason), month: Bodies.November);

        Assert.Equal(["October 1"], await ReadAsync<string>(api, "select AssetName from pub.vw_LookThroughHolding;"));
        Assert.Equal([(reason, Day(Bodies.October), null)], await ReadCoverageAsync(api));
    }

    [Fact]
    public async Task A_portfolio_that_gets_blocked_leaves_the_screen()
    {
        await using var api = await StartWithFundAsync();
        await api.SaveAsync(Bodies.Released(), month: Bodies.November);
        await api.SaveAsync(Bodies.Blocked("Rejected"), month: Bodies.November);

        Assert.Empty(await ReadAsync<string>(api, "select AssetName from pub.vw_LookThroughHolding;"));
        Assert.Empty(await ReadAsync<string>(api, "select Cnpj from pub.vw_CurrentPortfolio;"));
        Assert.Empty(await ReadAsync<string>(api, "select AssetName from pub.vw_HoldingHistory;"));
        Assert.Equal([("Rejected", null, null)], await ReadCoverageAsync(api));
    }

    /// <summary>The screen says "hidden by the manager until", so the date is of the first month to open.</summary>
    [Fact]
    public async Task Tell_when_the_next_hidden_portfolio_opens()
    {
        await using var api = await StartWithFundAsync();
        await api.SaveAsync(Bodies.Blocked("Hidden", Bodies.DaysFromNow(5)), month: September);
        await api.SaveAsync(Bodies.Released(), month: Bodies.October);
        await api.SaveAsync(Bodies.Blocked("Hidden", Bodies.DaysFromNow(60)), month: Bodies.November);
        Assert.Equal([("Hidden", Day(Bodies.October), Day(Bodies.DaysFromNow(60)))], await ReadCoverageAsync(api));

        await api.SaveAsync(Bodies.Blocked("Hidden", Bodies.DaysFromNow(30)), month: Bodies.October);

        Assert.Equal([("Hidden", null, Day(Bodies.DaysFromNow(5)))], await ReadCoverageAsync(api));
    }

    [Fact]
    public async Task Promise_no_date_when_it_is_unknown_or_has_passed()
    {
        await using var api = await StartWithFundAsync();
        await api.SaveAsync(Bodies.Blocked("Hidden", Bodies.DaysFromNow(-1)));
        Assert.Equal([("Hidden", null, null)], await ReadCoverageAsync(api));

        await api.SaveAsync(Bodies.Blocked("Hidden", Bodies.DaysFromNow(0)));

        Assert.Equal([("Hidden", null, Day(Bodies.DaysFromNow(0)))], await ReadCoverageAsync(api));
    }

    [Fact]
    public async Task An_old_portfolio_leaves_the_screen_by_itself()
    {
        await using var api = await StartWithFundAsync();
        var old = Bodies.Released();
        old["displayUntil"] = Bodies.DaysFromNow(0);
        await api.SaveAsync(old);
        Assert.Equal([("Open", Day(Bodies.November), null)], await ReadCoverageAsync(api));

        old["displayUntil"] = Bodies.DaysFromNow(-1);
        await api.SaveAsync(old);

        Assert.Empty(await ReadAsync<string>(api, "select Cnpj from pub.vw_CurrentPortfolio;"));
        Assert.Empty(await ReadAsync<string>(api, "select AssetName from pub.vw_LookThroughHolding;"));
        Assert.Equal([("Outdated", null, null)], await ReadCoverageAsync(api));
    }

    [Fact]
    public async Task The_history_has_every_released_month()
    {
        await using var api = await StartWithFundAsync();
        await api.SaveAsync(Bodies.Released("September", holdings: 1), month: September);
        await api.SaveAsync(Bodies.Blocked("Hidden"), month: Bodies.October);
        await api.SaveAsync(Bodies.Released("November", holdings: 1), month: Bodies.November);

        Assert.Equal(["September 1", "November 1"], await ReadAsync<string>(api, "select AssetName from pub.vw_HoldingHistory order by ReferenceDate;"));
    }

    [Fact]
    public async Task The_list_decides_which_funds_appear_and_with_which_names()
    {
        await using var api = await ApiSystem.StartAsync(server);
        await api.Database.AddFundAsync("10.406.511/0001-61", "BOVA11");
        await api.Database.AddFundAsync("10.406.511/0001-61", "BOVA99", "iShares Ibovespa");
        await api.Database.AddFundAsync("191", name: "Unknown to CVM");
        await api.SaveAsync(Bodies.Released(), Bodies.Bova11);
        await api.SaveAsync(Bodies.Released(), Persevera);

        Assert.Equal(
            [("00000000000191", null, "Unknown to CVM", "NotFound"),
            (Bodies.Bova11, "BOVA11", "ISHARES IBOVESPA CLASSE DE ÍNDICE", "Open"),
            (Bodies.Bova11, "BOVA99", "iShares Ibovespa", "Open")],
            await ReadAsync<(string, string?, string, string)>(api, "select Cnpj, Ticker, FundName, Status from pub.vw_Coverage order by Cnpj, Ticker;"));
        Assert.Equal(
            [("BOVA11", 3), ("BOVA99", 3)],
            await ReadAsync<(string, int)>(api, "select Ticker, count(*) from pub.vw_LookThroughHolding group by Ticker order by Ticker;"));
    }

    private async Task<ApiSystem> StartWithFundAsync()
    {
        var api = await ApiSystem.StartAsync(server);
        await api.Database.AddFundAsync(Bodies.Bova11, "BOVA11", "iShares Ibovespa");
        return api;
    }

    private static Task<IReadOnlyList<(string Status, DateTime? CurrentReferenceDate, DateTime? HiddenUntil)>> ReadCoverageAsync(ApiSystem api) =>
        ReadAsync<(string, DateTime?, DateTime?)>(api, "select Status, CurrentReferenceDate, HiddenUntil from pub.vw_Coverage;");

    private static async Task<IReadOnlyList<T>> ReadAsync<T>(ApiSystem api, string sql) =>
        await TestDatabase.QueryAsync<T>(sql, await api.Database.CreateIdentityAsync("portfolio_reader"));

    private static DateTime Day(string text) => DateOnly.ParseExact(text, "O", null).ToDateTime(TimeOnly.MinValue);
}
