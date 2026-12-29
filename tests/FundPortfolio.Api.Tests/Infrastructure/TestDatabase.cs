using Dapper;
using FundPortfolio.Api.Features.MigrateDatabase;
using FundPortfolio.Api.Shared.Database;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FundPortfolio.Api.Tests.Infrastructure;

/// <summary>A database with nothing but the list of funds, which belongs to another system.</summary>
internal sealed class TestDatabase
{
    private TestDatabase(string connectionString) => ConnectionString = connectionString;

    /// <summary>Of the owner of the database.</summary>
    public string ConnectionString { get; }

    public static async Task<TestDatabase> CreateAsync(SqlServer server)
    {
        var name = $"FundPortfolio{Guid.NewGuid():N}";
        var database = new TestDatabase(new SqlConnectionStringBuilder(server.ConnectionString) { InitialCatalog = name }.ConnectionString);
        await using (var connection = new SqlConnection(server.ConnectionString))
        {
            await connection.ExecuteAsync($"create database {name};");
        }

        await database.ExecuteAsync("create table dbo.FundList (Cnpj varchar(18) not null, Ticker varchar(10) null, FundName nvarchar(200) null);");
        return database;
    }

    public static async Task<TestDatabase> CreateWithTablesAsync(SqlServer server)
    {
        var database = await CreateAsync(server);
        var migration = new DatabaseMigration(
            Options.Create(new DatabaseOptions { ConnectionString = database.ConnectionString }),
            Options.Create(new FundListOptions()),
            NullLoggerFactory.Instance,
            NullLogger<DatabaseMigration>.Instance);
        Assert.True(migration.Run());
        return database;
    }

    /// <summary>Returns the connection string of a new identity that has this role in the database and nothing else.</summary>
    public async Task<string> CreateIdentityAsync(string role)
    {
        var login = $"test_{Guid.NewGuid():N}";
        var password = $"aA1!{Guid.NewGuid():N}";
        await ExecuteAsync($"create login {login} with password = '{password}'; create user {login} for login {login}; alter role {role} add member {login};");
        return new SqlConnectionStringBuilder(ConnectionString) { UserID = login, Password = password }.ConnectionString;
    }

    public Task AddFundAsync(string cnpj, string? ticker = null, string? name = null) =>
        ExecuteAsync("insert into dbo.FundList (Cnpj, Ticker, FundName) values (@cnpj, @ticker, @name);", new { cnpj, ticker, name });

    public async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.ExecuteAsync(sql, parameters);
    }

    public Task<IReadOnlyList<T>> QueryAsync<T>(string sql) => QueryAsync<T>(sql, ConnectionString);

    public static async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        return (await connection.QueryAsync<T>(sql)).AsList();
    }
}
