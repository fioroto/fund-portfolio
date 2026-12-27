using FundPortfolio.IntegrationTests.Infrastructure;
using Testcontainers.Azurite;
using Testcontainers.MsSql;

[assembly: AssemblyFixture(typeof(Containers))]

namespace FundPortfolio.IntegrationTests.Infrastructure;

/// <summary>One SQL Server and one storage emulator for the whole test run. Each test gets its own database.</summary>
public sealed class Containers : IAsyncLifetime
{
    private readonly MsSqlContainer _sqlServer = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    private readonly AzuriteContainer _storage = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:latest").Build();

    public string SqlServerConnectionString => _sqlServer.GetConnectionString();

    public string StorageConnectionString => _storage.GetConnectionString();

    public async ValueTask InitializeAsync() => await Task.WhenAll(_sqlServer.StartAsync(), _storage.StartAsync());

    public async ValueTask DisposeAsync()
    {
        await _sqlServer.DisposeAsync();
        await _storage.DisposeAsync();
    }
}
