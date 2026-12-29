using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dapper;
using FundPortfolio.Api.Tests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Api.Tests.Features.SavePortfolio;

public sealed class SavePortfolioTests(SqlServer server)
{
    [Fact]
    public async Task Creates_the_portfolio_and_then_replaces_it()
    {
        await using var api = await ApiSystem.StartAsync(server);

        using var created = await api.PutAsync(Bodies.Released("Banco do Brasil", holdings: 3));
        using var replaced = await api.PutAsync(Bodies.Released("Localiza", holdings: 2));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, replaced.StatusCode);
        Assert.Equal(["Localiza 1", "Localiza 2"], await ReadNamesAsync(api, "portfolio.Holding"));
        Assert.Equal([1], await api.Database.QueryAsync<int>("select count(*) from portfolio.Portfolio;"));
    }

    [Fact]
    public async Task Sending_the_same_again_does_no_harm()
    {
        await using var api = await ApiSystem.StartAsync(server);

        for (var time = 0; time < 3; time++)
        {
            await api.SaveAsync(Bodies.Released(holdings: 2));
        }

        Assert.Equal(["Banco do Brasil 1", "Banco do Brasil 2"], await ReadNamesAsync(api, "portfolio.Holding"));
    }

    [Fact]
    public async Task Keeps_what_was_there_before_each_correction()
    {
        await using var api = await ApiSystem.StartAsync(server);
        await api.SaveAsync(Bodies.Released("Banco do Brasil", holdings: 1));
        var before = Assert.Single(await api.Database.QueryAsync<string>("select convert(varchar(30), sysutcdatetime(), 126);"));

        await api.SaveAsync(Bodies.Blocked("Rejected"));

        Assert.Empty(await ReadNamesAsync(api, "portfolio.Holding"));
        Assert.Equal(["Banco do Brasil 1"], await ReadNamesAsync(api, $"portfolio.Holding for system_time as of '{before}'"));
        Assert.Equal([true], await api.Database.QueryAsync<bool>($"select IsReleased from portfolio.Portfolio for system_time as of '{before}';"));
        Assert.Equal([false], await api.Database.QueryAsync<bool>("select IsReleased from portfolio.Portfolio;"));
    }

    [Fact]
    public async Task A_portfolio_enters_whole_or_not_at_all()
    {
        await using var api = await ApiSystem.StartAsync(server);
        await api.SaveAsync(Bodies.Released("Banco do Brasil", holdings: 2));
        // The last step fails, when the portfolio that was there has already left.
        await api.Database.ExecuteAsync("create trigger portfolio.Fail on portfolio.Holding after insert as throw 50000, 'No space left.', 1;");
        var next = Bodies.Released("Localiza", holdings: 2);
        next["fundName"] = "Another name";

        using var response = await api.PutAsync(next);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(["Banco do Brasil 1", "Banco do Brasil 2"], await ReadNamesAsync(api, "portfolio.Holding"));
        Assert.Equal(["ISHARES IBOVESPA CLASSE DE ÍNDICE"], await api.Database.QueryAsync<string>("select FundName from portfolio.Portfolio;"));
    }

    [Fact]
    public async Task A_number_that_the_column_does_not_hold_changes_nothing()
    {
        await using var api = await ApiSystem.StartAsync(server);
        await api.SaveAsync(Bodies.Released("Banco do Brasil", holdings: 2));
        var tooLarge = Bodies.Released("Localiza", holdings: 2);
        tooLarge["holdings"]![1]!["marketValue"] = "123456789012345678901";

        using var response = await api.PutAsync(tooLarge);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(["Banco do Brasil 1", "Banco do Brasil 2"], await ReadNamesAsync(api, "portfolio.Holding"));
    }

    [Fact]
    public async Task Does_not_wait_for_the_portfolios_that_others_are_changing()
    {
        await using var api = await ApiSystem.StartAsync(server);
        await api.SaveAsync(Bodies.Released(), month: Bodies.October);
        await using var other = new SqlConnection(api.Database.ConnectionString);
        await other.OpenAsync(TestContext.Current.CancellationToken);
        await using var change = await other.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await other.ExecuteAsync("update portfolio.Portfolio set FundName = 'Another name';", transaction: change);

        // With this many assets, SQL Server prefers to read the table of portfolios from end to end.
        using var response = await api.PutAsync(Bodies.Released(holdings: 2000), month: Bodies.November);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Requests_for_the_same_month_at_the_same_time_leave_one_whole_portfolio()
    {
        await using var api = await ApiSystem.StartAsync(server);

        var statuses = await Task.WhenAll(Enumerable.Range(1, 8).Select(async sender =>
        {
            using var response = await api.PutAsync(Bodies.Released($"Sender {sender}, asset", holdings: 20));
            return response.StatusCode;
        }));

        Assert.Single(statuses, HttpStatusCode.Created);
        Assert.All(statuses, status => Assert.Contains(status, new[] { HttpStatusCode.Created, HttpStatusCode.NoContent, HttpStatusCode.Conflict }));
        var names = await ReadNamesAsync(api, "portfolio.Holding");
        var sender = names[0].Split(',')[0];
        Assert.Equal([.. Enumerable.Range(1, 20).Select(order => $"{sender}, asset {order}")], names);
    }

    [Theory]
    [InlineData("fundName", null)]
    [InlineData("fundName", "null")]
    [InlineData("isReleased", null)]
    [InlineData("isReleased", "\"yes\"")]
    [InlineData("blockReason", "\"Lost\"")]
    [InlineData("netAssetValue", "\"eight billion\"")]
    [InlineData("presentation", "1")]
    [InlineData("displayUntil", "\"30/11/2026\"")]
    [InlineData("sourceFile", null)]
    [InlineData("scriptVersion", "\"a version with more than twenty letters\"")]
    [InlineData("contentHash", "\"0123\"")]
    [InlineData("holdings", "null")]
    [InlineData("holdings", "[null]")]
    [InlineData("color", "\"blue\"")]
    public Task Refuses_a_wrong_portfolio_and_says_why(string field, string? json) =>
        AssertRefusedAsync(field, body => Change(body, field, json));

    [Theory]
    [InlineData("holdingKind", null)]
    [InlineData("assetType", "\"Painting\"")]
    [InlineData("assetName", null)]
    [InlineData("isin", "\"BRBBASACNOR34\"")]
    [InlineData("maturityDate", "\"2033-02-30\"")]
    [InlineData("heldFundCnpj", "\"10.406.511/0001-61\"")]
    [InlineData("marketValue", null)]
    [InlineData("marketValue", "null")]
    [InlineData("price", "10")]
    public Task Refuses_a_wrong_asset_and_says_why(string field, string? json) =>
        AssertRefusedAsync(field, body => Change(body["holdings"]![1]!.AsObject(), field, json));

    [Theory]
    [InlineData("blockReason", "\"Hidden\"")]
    [InlineData("netAssetValue", null)]
    [InlineData("hiddenPercentage", null)]
    [InlineData("undetailedPercentage", null)]
    [InlineData("presentation", null)]
    [InlineData("displayUntil", null)]
    public Task Refuses_a_released_portfolio_that_is_not_complete(string field, string? json) =>
        AssertRefusedAsync("A released portfolio has every figure", body => Change(body, field, json));

    [Fact]
    public Task Refuses_a_blocked_portfolio_without_a_reason() =>
        AssertRefusedAsync("A blocked portfolio has a reason and no assets.", body =>
        {
            body["isReleased"] = false;
            body["holdings"] = new JsonArray();
        });

    [Fact]
    public Task Refuses_a_blocked_portfolio_that_shows_assets() =>
        AssertRefusedAsync("A blocked portfolio has a reason and no assets.", body =>
        {
            body["isReleased"] = false;
            body["blockReason"] = "Hidden";
        });

    [Theory]
    [InlineData("10.406.511-0001-61", Bodies.November)]
    [InlineData("1040651100016", Bodies.November)]
    [InlineData(Bodies.Bova11, "2026-11")]
    [InlineData(Bodies.Bova11, "2026-11-29")]
    [InlineData(Bodies.Bova11, "2026-11-31")]
    public async Task Refuses_an_address_that_is_not_of_a_fund_and_a_month(string cnpj, string month)
    {
        await using var api = await ApiSystem.StartAsync(server);

        using var response = await api.PutAsync(Bodies.Released(), cnpj, month);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("", "application/json", HttpStatusCode.BadRequest)]
    [InlineData("{ \"fundName\": ", "application/json", HttpStatusCode.BadRequest)]
    [InlineData("fundName=A", "application/x-www-form-urlencoded", HttpStatusCode.UnsupportedMediaType)]
    public async Task Refuses_what_is_not_json(string text, string mediaType, HttpStatusCode expected)
    {
        await using var api = await ApiSystem.StartAsync(server);
        using var content = new StringContent(text, encoding: null, mediaType);

        using var response = await api.Client.PutAsync(ApiSystem.Address(), content, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private async Task AssertRefusedAsync(string reason, Action<JsonObject> spoil)
    {
        await using var api = await ApiSystem.StartAsync(server);
        var body = Bodies.Released(holdings: 2);
        spoil(body);

        using var response = await api.PutAsync(body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var answer = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains(reason, answer, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await api.Database.QueryAsync<int>("select 1 from portfolio.Portfolio;"));
    }

    /// <summary>Without <paramref name="json"/>, takes the field away.</summary>
    private static void Change(JsonObject item, string field, string? json)
    {
        item.Remove(field);
        if (json is not null)
        {
            item.Add(field, JsonNode.Parse(json, documentOptions: new JsonDocumentOptions()));
        }
    }

    private static Task<IReadOnlyList<string>> ReadNamesAsync(ApiSystem api, string table) =>
        api.Database.QueryAsync<string>($"select AssetName from {table} order by SortOrder;");
}
