using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FundPortfolio.Api.Tests.Infrastructure;

/// <summary>The whole API, with a database of its own and an identity that has only the role that it has in production.</summary>
internal sealed class ApiSystem : WebApplicationFactory<Program>
{
    private readonly string _connectionString;

    private ApiSystem(TestDatabase database, string connectionString)
    {
        Database = database;
        _connectionString = connectionString;
        Client = CreateClient();
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Tokens.Create());
    }

    public TestDatabase Database { get; }

    /// <summary>Has a token with the role.</summary>
    public HttpClient Client { get; }

    public static async Task<ApiSystem> StartAsync(SqlServer server)
    {
        var database = await TestDatabase.CreateWithTablesAsync(server);
        return new ApiSystem(database, await database.CreateIdentityAsync("portfolio_writer"));
    }

    /// <summary>With a database that nobody answers for.</summary>
    public static ApiSystem StartWithoutDatabase() =>
        new(database: null!, "Server=127.0.0.1,1;Database=FundPortfolio;User Id=sa;Password=none;Connect Timeout=1");

    public Task<HttpResponseMessage> PutAsync(JsonNode? body, string cnpj = Bodies.Bova11, string month = Bodies.November) =>
        Client.PutAsync(Address(cnpj, month), Bodies.ToContent(body), TestContext.Current.CancellationToken);

    /// <summary>Registers what must be there before the test begins.</summary>
    public async Task SaveAsync(JsonNode body, string cnpj = Bodies.Bova11, string month = Bodies.November)
    {
        using var response = await PutAsync(body, cnpj, month);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    public Task<HttpResponseMessage> GetAsync(string address) => Client.GetAsync(new Uri(address, UriKind.Relative), TestContext.Current.CancellationToken);

    public async Task<JsonArray> ReadListAsync(string address)
    {
        using var response = await GetAsync(address);
        response.EnsureSuccessStatusCode();
        return Assert.IsType<JsonArray>(JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)));
    }

    public static Uri Address(string cnpj = Bodies.Bova11, string month = Bodies.November) => new($"/funds/{cnpj}/portfolios/{month}", UriKind.Relative);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Otherwise the settings of a developer's machine would be here too.
        builder.UseEnvironment("Production");
        builder.UseSetting("Database:ConnectionString", _connectionString);
        foreach (var (name, value) in Tokens.Settings)
        {
            builder.UseSetting(name, value);
        }
    }
}
