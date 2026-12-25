using Dapper;
using FundPortfolio.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.IntegrationTests.Features.MigrateDatabase;

public sealed class MigrateDatabaseTests(Containers containers)
{
    private static readonly string[] ContractViews =
        ["vw_Coverage", "vw_CurrentPortfolio", "vw_DeclaredHolding", "vw_HoldingHistory", "vw_LookThroughHolding"];

    [Fact]
    public async Task Creates_the_contract_and_can_run_again()
    {
        var system = await IngestionSystem.CreateAsync(containers);

        Assert.True(await system.RunAsync("migrate"));
        Assert.True(await system.RunAsync("migrate"));

        var views = await system.QueryAsync<string>("select name from sys.views where schema_name(schema_id) = 'pub' order by name;");
        Assert.Equal(ContractViews, views);
    }

    [Fact]
    public async Task Reads_a_fund_list_that_uses_other_names_and_formats()
    {
        var system = await IngestionSystem.CreateAsync(containers);
        await system.ExecuteAsync("create schema registry;");
        await system.ExecuteAsync("create table registry.Product ([Document Number] bigint, Symbol char(10), Title char(100));");
        await system.ExecuteAsync(
            "insert into registry.Product values (10406511000161, 'bova11', ' iShares Ibovespa'), (191, null, 'Fund with leading zeros'), (272, '', '');");
        system.Settings["FundList:Table"] = "registry.Product";
        system.Settings["FundList:CnpjColumn"] = "[Document Number]";
        system.Settings["FundList:TickerColumn"] = "Symbol";
        system.Settings["FundList:NameColumn"] = "Title";

        Assert.True(await system.RunAsync("migrate"));

        var funds = await system.QueryAsync<(string Cnpj, string? Ticker, string? Name)>(
            "select Cnpj, Ticker, FundName from ingestion.vw_FundList order by Cnpj;");
        Assert.Equal(
            [("00000000000191", null, "Fund with leading zeros"), ("00000000000272", null, null), ("10406511000161", "BOVA11", "iShares Ibovespa")],
            funds);
    }

    [Fact]
    public async Task Reads_a_fund_list_with_another_collation()
    {
        var system = await IngestionSystem.CreateAsync(containers);
        await system.ExecuteAsync(
            "alter table dbo.FundList alter column Cnpj varchar(18) collate Latin1_General_BIN2 not null;"
            + "alter table dbo.FundList alter column Ticker varchar(10) collate Latin1_General_BIN2;"
            + "alter table dbo.FundList alter column FundName nvarchar(200) collate Latin1_General_BIN2;");
        await system.AddFundAsync("10.406.511/0001-61", "BOVA11", "iShares Ibovespa");

        Assert.True(await system.RunAsync("migrate"));

        foreach (var view in ContractViews)
        {
            Assert.Equal(view == "vw_Coverage" ? [1] : [0], await system.QueryAsync<int>($"select count(*) from pub.{view};"));
        }
    }

    [Theory]
    [InlineData("FundList:Table", "dbo.FundList; drop table dbo.FundList")]
    [InlineData("FundList:CnpjColumn", "Cnpj, 1")]
    [InlineData("Storage:ContainerName", "")]
    [InlineData("Database:ConnectionString", "")]
    public async Task Refuses_to_start_with_a_wrong_configuration(string key, string value)
    {
        var system = await IngestionSystem.CreateAsync(containers);
        system.Settings[key] = value;

        Assert.False(await system.RunAsync("migrate"));

        // The first script creates the schemas, so not even that one ran.
        Assert.Empty(await system.QueryAsync<string>("select name from sys.schemas where name = 'pub';"));
    }

    [Fact]
    public async Task Api_reads_the_contract_and_nothing_else()
    {
        // In production the migration has an identity of its own, which is not the owner of the database.
        var system = await IngestionSystem.CreateAsync(containers);
        await system.UseRoleAsync("db_owner");
        Assert.True(await system.RunAsync("migrate"));
        await system.ExecuteAsync("create user ApiUser without login; alter role portfolio_reader add member ApiUser;");

        await using var connection = new SqlConnection(system.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await connection.ExecuteAsync("execute as user = 'ApiUser';");

        foreach (var view in ContractViews)
        {
            Assert.Equal(0, await connection.ExecuteScalarAsync<int>($"select count(*) from pub.{view};"));
        }

        foreach (var table in new[] { "portfolio.Portfolio", "portfolio.Publication", "ingestion.SourceFile", "ingestion.vw_FundList" })
        {
            var exception = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteScalarAsync<int>($"select count(*) from {table};"));
            Assert.Contains("permission was denied", exception.Message, StringComparison.Ordinal);
        }
    }
}
