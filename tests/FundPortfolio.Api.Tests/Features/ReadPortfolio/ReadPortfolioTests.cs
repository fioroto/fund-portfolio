using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using FundPortfolio.Api.Contract;
using FundPortfolio.Api.Tests.Infrastructure;

namespace FundPortfolio.Api.Tests.Features.ReadPortfolio;

public sealed class ReadPortfolioTests(SqlServer server)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Gives_back_a_portfolio_as_it_came()
    {
        await using var api = await ApiSystem.StartAsync(server);
        var sent = Bodies.Portfolio(holdings: 12);
        await api.SaveAsync(sent);

        await AssertGivesBackAsync(api, sent);
    }

    [Fact]
    public async Task Leaves_empty_what_did_not_come()
    {
        await using var api = await ApiSystem.StartAsync(server);
        var sent = Bodies.Portfolio(holdings: 0);
        sent.Remove("hiddenUntil");
        sent["holdings"] = JsonNode.Parse("""[{ "holdingKind": "Derivative", "assetType": "Other", "assetName": "Não identificado", "marketValue": 0 }]""");
        await api.SaveAsync(sent);

        await AssertGivesBackAsync(api, sent);
    }

    [Theory]
    [InlineData(Bodies.Bova11, Bodies.October, HttpStatusCode.NotFound)]
    [InlineData("44417598000194", Bodies.November, HttpStatusCode.NotFound)]
    [InlineData("1", Bodies.November, HttpStatusCode.BadRequest)]
    [InlineData(Bodies.Bova11, "november", HttpStatusCode.BadRequest)]
    public async Task Says_when_there_is_nothing_and_when_the_address_is_wrong(string cnpj, string month, HttpStatusCode expected)
    {
        await using var api = await ApiSystem.StartAsync(server);
        await api.SaveAsync(Bodies.Portfolio());

        using var response = await api.GetAsync($"/funds/{cnpj}/portfolios/{month}");

        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task AssertGivesBackAsync(ApiSystem api, JsonObject sent)
    {
        using var response = await api.GetAsync($"/funds/{Bodies.Bova11}/portfolios/{Bodies.November}");
        var received = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equivalent(sent.Deserialize<Portfolio>(Json), JsonSerializer.Deserialize<Portfolio>(received, Json), strict: true);
    }
}
