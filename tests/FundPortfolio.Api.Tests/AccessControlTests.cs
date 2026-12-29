using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using FundPortfolio.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FundPortfolio.Api.Tests;

public sealed class AccessControlTests
{
    private static readonly string[] OpenAddresses = ["/health/live", "/health/ready"];

    /// <summary>A new address is born closed. To open one, its author has to say so here too.</summary>
    [Fact]
    public async Task Only_the_health_of_the_api_is_open()
    {
        await using var api = ApiSystem.StartWithoutDatabase();

        var endpoints = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

        Assert.Equal(
            OpenAddresses,
            endpoints.Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null).Select(endpoint => endpoint.RoutePattern.RawText));
    }

    [Theory]
    [InlineData("GET", "/funds")]
    [InlineData("GET", "/portfolios")]
    [InlineData("GET", "/funds/10406511000161/portfolios/2026-11-30")]
    [InlineData("PUT", "/funds/10406511000161/portfolios/2026-11-30")]
    [InlineData("DELETE", "/funds/10406511000161/portfolios/2026-11-30")]
    [InlineData("GET", "/an-address-that-does-not-exist")]
    [InlineData("GET", "/openapi/v1.json")]
    public async Task Asks_for_a_token(string method, string address)
    {
        await using var api = ApiSystem.StartWithoutDatabase();

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(api, method, address, token: null));
    }

    [Fact]
    public async Task Refuses_a_token_that_is_not_for_this_api()
    {
        await using var api = ApiSystem.StartWithoutDatabase();

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(api, "GET", "/funds", "not a token"));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(api, "GET", "/funds", Tokens.Create(audience: "another-api")));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(api, "GET", "/funds", Tokens.Create(lifetime: TimeSpan.FromMinutes(-10))));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(api, "GET", "/funds", Tokens.Create(key: RandomNumberGenerator.GetBytes(32))));
    }

    [Fact]
    public async Task Refuses_a_program_without_the_role()
    {
        await using var api = ApiSystem.StartWithoutDatabase();

        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(api, "GET", "/funds", Tokens.Create(role: "Portfolios.Read")));
    }

    private static async Task<HttpStatusCode> SendAsync(ApiSystem api, string method, string address, string? token)
    {
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(address, UriKind.Relative));
        request.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }
}
