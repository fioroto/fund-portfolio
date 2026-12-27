using Dapper;
using FundPortfolio.Ingestion;
using FundPortfolio.Ingestion.Features.DownloadSourceFiles;
using FundPortfolio.Ingestion.Shared.Execution;
using FundPortfolio.Tests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FundPortfolio.IntegrationTests.Infrastructure;

/// <summary>The whole program running against its own empty database, with the clock under control.</summary>
internal sealed class IngestionSystem
{
    private readonly Containers _containers;
    private readonly string _databaseName = $"FundPortfolio{Guid.NewGuid():N}";
    private readonly string _containerName = $"cvm{Guid.NewGuid():N}";

    private IngestionSystem(Containers containers) => _containers = containers;

    /// <summary>25 December 2026, 9 a.m. in São Paulo.</summary>
    public FixedClock Clock { get; } = new(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));

    public FakeCvm Cvm { get; } = new();

    /// <summary>
    /// The excerpts are of 2026, and the views compare their age with the clock of the database, which nobody controls.
    /// So nothing gets old here, except in the test that is about it.
    /// </summary>
    public Dictionary<string, string?> Settings { get; } = new()
    {
        ["PublishPortfolios:MaxEtfAgeInMonths"] = "1200",
        ["PublishPortfolios:MaxFundAgeInMonths"] = "1200",
    };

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

    /// <summary>Publishes the real excerpts of November 2026, and asks CVM only for them.</summary>
    public void PublishExcerpt()
    {
        Settings["DownloadSourceFiles:MonthsToKeepUpToDate"] = "1";
        Settings["DownloadSourceFiles:FirstCompanyFormYear"] = "2026";
        Settings["DownloadSourceFiles:FirstReferenceFormYear"] = "2026";
        Cvm.Publish("cda_fi_202611.zip", CdaExcerpt.Load().ToZip());
        Cvm.Publish("cad_cia_aberta.csv", CompanyExcerpt.Register());
        Cvm.Publish("fca_cia_aberta_2026.zip", CompanyExcerpt.RegistrationForms());
        Cvm.Publish("fre_cia_aberta_2026.zip", CompanyExcerpt.ReferenceForms());
    }

    /// <summary>From now on the program connects with an identity that only has this database role.</summary>
    public async Task UseRoleAsync(string role)
    {
        var login = $"test_{Guid.NewGuid():N}";
        var password = $"aA1!{Guid.NewGuid():N}";
        await ExecuteAsync($"create login {login} with password = '{password}'; create user {login} for login {login}; alter role {role} add member {login};");
        Settings["Database:ConnectionString"] = new SqlConnectionStringBuilder(ConnectionString) { UserID = login, Password = password }.ConnectionString;
    }

    public async Task<bool> RunAsync(string command)
    {
        using var host = BuildHost();
        return await IngestionApplication.RunAsync(host, command);
    }

    /// <summary>Runs a single slice, with what is already in the database.</summary>
    public async Task<bool> RunAsync<THandler>()
        where THandler : IFeatureHandler
    {
        using var host = BuildHost();
        return await IngestionApplication.RunAsync(host, [typeof(THandler)]);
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

    private IHost BuildHost()
    {
        var builder = IngestionApplication.CreateBuilder([]);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = ConnectionString,
            ["Storage:ConnectionString"] = _containers.StorageConnectionString,
            ["Storage:ContainerName"] = _containerName,
            ["DownloadSourceFiles:RetryDelay"] = "00:00:00.001",
            ["Logging:LogLevel:Default"] = "Warning",
        });
        builder.Configuration.AddInMemoryCollection(Settings);
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddHttpClient<CvmClient>().ConfigurePrimaryHttpMessageHandler(() => Cvm);
        return builder.Build();
    }
}
