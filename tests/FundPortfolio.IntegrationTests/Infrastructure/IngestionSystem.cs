using Dapper;
using FundPortfolio.Ingestion;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace FundPortfolio.IntegrationTests.Infrastructure;

/// <summary>The whole program running against its own empty database, with the clock under control.</summary>
internal sealed class IngestionSystem
{
    private readonly Containers _containers;
    private readonly string _databaseName = $"FundPortfolio{Guid.NewGuid():N}";
    private readonly string _containerName = $"cvm{Guid.NewGuid():N}";

    private IngestionSystem(Containers containers) => _containers = containers;

    /// <summary>25 December 2026, 9 a.m. in São Paulo.</summary>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));

    public Dictionary<string, string?> Settings { get; } = [];

    public string ConnectionString =>
        new SqlConnectionStringBuilder(_containers.SqlServerConnectionString) { InitialCatalog = _databaseName }.ConnectionString;

    /// <summary>Creates the database with the table of funds that belongs to another team.</summary>
    public static async Task<IngestionSystem> CreateAsync(Containers containers)
    {
        var system = new IngestionSystem(containers);
        await using var server = new SqlConnection(containers.SqlServerConnectionString);
        await server.ExecuteAsync($"create database {system._databaseName};");
        await system.ExecuteAsync("create table dbo.FundList (Cnpj varchar(18) not null, Ticker varchar(10) null, FundName nvarchar(200) null);");
        return system;
    }

    public async Task<bool> RunAsync(string command)
    {
        var builder = IngestionApplication.CreateBuilder([command]);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = ConnectionString,
            ["Storage:ConnectionString"] = _containers.StorageConnectionString,
            ["Storage:ContainerName"] = _containerName,
        });
        builder.Configuration.AddInMemoryCollection(Settings);
        builder.Services.AddSingleton<TimeProvider>(Clock);
        using var host = builder.Build();
        return await IngestionApplication.RunAsync(host, command);
    }

    public async Task AddFundAsync(string cnpj, string? ticker = null, string? name = null) =>
        await ExecuteAsync("insert into dbo.FundList (Cnpj, Ticker, FundName) values (@cnpj, @ticker, @name);", new { cnpj, ticker, name });

    public async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.ExecuteAsync(sql, parameters);
    }

    public async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = new SqlConnection(ConnectionString);
        return (await connection.QueryAsync<T>(sql, parameters)).AsList();
    }
}
