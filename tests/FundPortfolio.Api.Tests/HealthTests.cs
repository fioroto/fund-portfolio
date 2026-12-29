using System.Net;
using FundPortfolio.Api.Tests.Infrastructure;

namespace FundPortfolio.Api.Tests;

public sealed class HealthTests(SqlServer server)
{
    [Fact]
    public async Task Is_ready_when_the_database_answers()
    {
        await using var api = await ApiSystem.StartAsync(server);

        Assert.Equal(HttpStatusCode.OK, await AskAsync(api, "/health/live"));
        Assert.Equal(HttpStatusCode.OK, await AskAsync(api, "/health/ready"));
    }

    /// <summary>Starting the API again would not bring the database back.</summary>
    [Fact]
    public async Task Is_alive_but_not_ready_without_the_database()
    {
        await using var api = ApiSystem.StartWithoutDatabase();

        Assert.Equal(HttpStatusCode.OK, await AskAsync(api, "/health/live"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await AskAsync(api, "/health/ready"));
    }

    private static async Task<HttpStatusCode> AskAsync(ApiSystem api, string address)
    {
        using var client = api.CreateClient();
        using var response = await client.GetAsync(new Uri(address, UriKind.Relative), TestContext.Current.CancellationToken);
        return response.StatusCode;
    }
}
