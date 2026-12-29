using FundPortfolio.Api.Tests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Api.Tests.Features.MigrateDatabase;

public sealed class MigrateDatabaseTests(SqlServer server)
{
    private static readonly string[] PublicViews = ["vw_Coverage", "vw_CurrentPortfolio", "vw_HoldingHistory", "vw_LookThroughHolding"];

    [Fact]
    public async Task Creates_the_tables_and_can_run_again()
    {
        var database = await TestDatabase.CreateAsync(server);

        // In production the migration has an identity of its own, which is not the owner of the server.
        var owner = await database.CreateIdentityAsync("db_owner");
        var first = await MigrateCommand.RunAsync(owner);
        var second = await MigrateCommand.RunAsync(owner);

        Assert.True(first.ExitCode == 0, first.Output);
        Assert.True(second.ExitCode == 0, second.Output);
        Assert.Equal(PublicViews, await database.QueryAsync<string>("select name from sys.views where schema_name(schema_id) = 'pub' order by name;"));
    }

    [Fact]
    public async Task Reads_a_fund_list_that_uses_other_names_and_formats()
    {
        var database = await TestDatabase.CreateAsync(server);
        await database.ExecuteAsync("create schema registry;");
        await database.ExecuteAsync("create table registry.Product ([Document Number] bigint, Symbol char(10), Title char(100));");
        await database.ExecuteAsync(
            "insert into registry.Product values (10406511000161, 'bova11', ' iShares Ibovespa'), (191, null, 'Fund with leading zeros'), (272, '', '');");

        var (exitCode, output) = await MigrateCommand.RunAsync(
            database.ConnectionString,
            ("FundList__Table", "registry.Product"),
            ("FundList__CnpjColumn", "[Document Number]"),
            ("FundList__TickerColumn", "Symbol"),
            ("FundList__NameColumn", "Title"));

        Assert.True(exitCode == 0, output);
        Assert.Equal(
            [("00000000000191", null, "Fund with leading zeros"), ("00000000000272", null, null), (Bodies.Bova11, "BOVA11", "iShares Ibovespa")],
            await database.QueryAsync<(string Cnpj, string? Ticker, string? Name)>("select Cnpj, Ticker, FundName from portfolio.vw_FundList order by Cnpj;"));
    }

    [Fact]
    public async Task Reads_a_fund_list_with_another_collation()
    {
        var database = await TestDatabase.CreateAsync(server);
        await database.ExecuteAsync(
            "alter table dbo.FundList alter column Cnpj varchar(18) collate Latin1_General_BIN2 not null;"
            + "alter table dbo.FundList alter column Ticker varchar(10) collate Latin1_General_BIN2;"
            + "alter table dbo.FundList alter column FundName nvarchar(200) collate Latin1_General_BIN2;");
        await database.AddFundAsync("10.406.511/0001-61", "BOVA11", "iShares Ibovespa");

        var (exitCode, output) = await MigrateCommand.RunAsync(database.ConnectionString);

        Assert.True(exitCode == 0, output);
        foreach (var view in PublicViews)
        {
            Assert.Equal(view == "vw_Coverage" ? [1] : [0], await database.QueryAsync<int>($"select count(*) from pub.{view};"));
        }
    }

    [Theory]
    [InlineData("FundList__Table", "dbo.FundList; drop table dbo.FundList")]
    [InlineData("FundList__CnpjColumn", "Cnpj, 1")]
    [InlineData("Database__ConnectionString", "")]
    public async Task Refuses_wrong_settings_before_it_changes_anything(string name, string value)
    {
        var database = await TestDatabase.CreateAsync(server);

        var (exitCode, output) = await MigrateCommand.RunAsync(database.ConnectionString, (name, value));

        Assert.Equal(1, exitCode);
        Assert.Contains(name.Split("__")[1], output, StringComparison.Ordinal);
        Assert.Empty(await database.QueryAsync<string>("select name from sys.schemas where name in ('portfolio', 'pub');"));
    }

    [Fact]
    public async Task A_database_that_does_not_answer_ends_the_command_with_an_error_that_says_so()
    {
        var (exitCode, output) = await MigrateCommand.RunAsync("Server=127.0.0.1,1;Database=FundPortfolio;User Id=sa;Password=none;Connect Timeout=1");

        Assert.Equal(1, exitCode);
        Assert.Contains("The migration stopped", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled exception", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Who_feeds_the_screen_reads_the_views_and_nothing_else()
    {
        var database = await TestDatabase.CreateWithTablesAsync(server);
        var reader = await database.CreateIdentityAsync("portfolio_reader");

        foreach (var view in PublicViews)
        {
            Assert.Equal([0], await TestDatabase.QueryAsync<int>($"select count(*) from pub.{view};", reader));
        }

        foreach (var table in new[] { "portfolio.Portfolio", "portfolio.Holding", "portfolio.ReplacedHolding", "portfolio.vw_FundList", "dbo.FundList" })
        {
            var exception = await Assert.ThrowsAsync<SqlException>(() => TestDatabase.QueryAsync<int>($"select count(*) from {table};", reader));
            Assert.Contains("permission was denied", exception.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("alter table portfolio.Portfolio add Color varchar(10);")]
    [InlineData("alter table portfolio.Holding set (system_versioning = off);")]
    [InlineData("delete from dbo.FundList;")]
    public async Task The_identity_of_the_api_does_not_change_the_structure_nor_the_list_of_funds(string sql)
    {
        var database = await TestDatabase.CreateWithTablesAsync(server);
        var writer = await database.CreateIdentityAsync("portfolio_writer");

        await Assert.ThrowsAsync<SqlException>(() => TestDatabase.QueryAsync<int>(sql, writer));
    }
}
