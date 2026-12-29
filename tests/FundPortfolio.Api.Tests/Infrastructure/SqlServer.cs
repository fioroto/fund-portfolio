using FundPortfolio.Api.Tests.Infrastructure;
using Testcontainers.MsSql;

[assembly: AssemblyFixture(typeof(SqlServer))]

namespace FundPortfolio.Api.Tests.Infrastructure;

/// <summary>One SQL Server for the whole test run. Each test gets a database of its own.</summary>
public sealed class SqlServer : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
