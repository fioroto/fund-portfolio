using FundPortfolio.Ingestion.Features.DownloadSourceFiles;
using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.IntegrationTests.Infrastructure;
using FundPortfolio.Tests.Support;

namespace FundPortfolio.IntegrationTests.Features.ImportPortfolios;

public sealed class ImportPortfoliosTests(Containers containers)
{
    private const string November = "cda_fi_202611.zip";

    [Fact]
    public async Task Stores_the_funds_of_the_list_and_the_funds_inside_them()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11, CdaExcerpt.FeederFund);

        Assert.True(await ImportAsync(system));

        Assert.Equal(
            [$"{CdaExcerpt.FeederFund} 1 Valid", $"{CdaExcerpt.Ivvb11} 1 Valid", $"{CdaExcerpt.MasterFund} 1 Valid"],
            await PortfoliosAsync(system));
        Assert.Equal([99.873317m, 0.142940m, 0.016793m, -0.033050m], await system.QueryAsync<decimal>(
            """
            select holding.Weight
            from portfolio.Holding as holding
            join portfolio.Portfolio as portfolio on portfolio.PortfolioId = holding.PortfolioId
            where portfolio.Cnpj = @cnpj
            order by holding.SortOrder;
            """,
            new { cnpj = CdaExcerpt.Ivvb11 }));
        Assert.Equal(["BRPETRACNPR6"], await system.QueryAsync<string>(
            "select distinct Isin from portfolio.DeclaredAsset where AssetKey = 'EQUITY|PETR4' and Isin is not null;"));
    }

    [Fact]
    public async Task Running_again_writes_nothing()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11, CdaExcerpt.Bova11);
        await ImportAsync(system);
        var before = await CountRowsAsync(system);

        Assert.True(await ImportAsync(system));
        system.Settings["ImportPortfolios:RereadAll"] = "true";
        Assert.True(await ImportAsync(system));

        Assert.Equal(before, await CountRowsAsync(system));
    }

    [Fact]
    public async Task A_correction_is_a_new_version_only_of_the_funds_that_changed()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11, CdaExcerpt.Bova11);
        await ImportAsync(system);

        system.Cvm.Publish(November, CdaExcerpt.Load().Replace("8272629586.85", "8272629586.95").ToZip());
        Assert.True(await ImportAsync(system));

        Assert.Equal(
            [$"{CdaExcerpt.Bova11} 1 Valid", $"{CdaExcerpt.Ivvb11} 1 Valid", $"{CdaExcerpt.Ivvb11} 2 Valid"],
            await PortfoliosAsync(system));
    }

    [Fact]
    public async Task A_fund_added_to_the_list_gets_the_stored_months_without_a_download()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11);
        system.Settings["DownloadSourceFiles:MonthsToKeepUpToDate"] = "2";
        system.Cvm.Publish("cda_fi_202610.zip", CdaExcerpt.Load().MoveTo(new DateOnly(2026, 10, 31)).ToZip());
        Assert.True(await ImportAsync(system));
        system.Cvm.ForgetRequests();

        await system.AddFundAsync(CdaExcerpt.Bova11);
        Assert.True(await ImportAsync(system));

        Assert.Empty(system.Cvm.Sent);
        Assert.Equal(["2026-10-31", "2026-11-30"], await system.QueryAsync<string>(
            "select convert(char(10), ReferenceDate, 23) from portfolio.Portfolio where Cnpj = @cnpj order by ReferenceDate;", new { cnpj = CdaExcerpt.Bova11 }));
    }

    [Fact]
    public async Task A_broken_file_is_refused_and_the_good_one_enters_in_the_next_run()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11);
        await ImportAsync(system);
        var good = CdaExcerpt.Load().Replace("8272629586.85", "8272629586.95").ToZip();

        foreach (var broken in new[] { "<!DOCTYPE html>"u8.ToArray(), good[..(good.Length / 2)], CdaExcerpt.Load().RemoveFile("cda_fie").ToZip() })
        {
            system.Cvm.Publish(November, broken);
            Assert.False(await ImportAsync(system));
        }

        Assert.Equal([$"{CdaExcerpt.Ivvb11} 1 Valid"], await PortfoliosAsync(system));
        Assert.Equal(["Imported", "Rejected", "Rejected", "Rejected"], await system.QueryAsync<string>(
            "select Status from ingestion.SourceFile where FileName = @November order by Status;", new { November }));

        system.Cvm.Publish(November, good);
        Assert.True(await ImportAsync(system));
        Assert.Equal([$"{CdaExcerpt.Ivvb11} 1 Valid", $"{CdaExcerpt.Ivvb11} 2 Valid"], await PortfoliosAsync(system));
    }

    [Fact]
    public async Task A_portfolio_that_does_not_add_up_is_stored_with_the_reason_and_without_holdings()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11);
        system.Cvm.Publish(November, CdaExcerpt.Load().Replace("8272629586.85", "4000000000.00").ToZip());

        Assert.True(await ImportAsync(system));

        Assert.Equal(["The weights add up to 48.42 % of the net asset value."], await system.QueryAsync<string>("select RejectionReason from portfolio.Portfolio where Status = 'Rejected';"));
        Assert.Equal([0], await system.QueryAsync<int>("select count(*) from portfolio.Holding;"));
    }

    [Fact]
    public async Task The_portfolio_of_october_delivered_again_as_november_is_rejected()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11, CdaExcerpt.Bova11);
        system.Settings["DownloadSourceFiles:MonthsToKeepUpToDate"] = "2";
        system.Cvm.Publish("cda_fi_202610.zip", CdaExcerpt.Load().MoveTo(new DateOnly(2026, 10, 31)).ToZip());
        system.Cvm.Publish(November, CdaExcerpt.Load().Replace("8283122873.20", "8283122873.19").ToZip());

        Assert.True(await ImportAsync(system));

        Assert.Equal(
            [$"{CdaExcerpt.Bova11} 2026-10-31 ", $"{CdaExcerpt.Bova11} 2026-11-30 ", $"{CdaExcerpt.Ivvb11} 2026-10-31 ",
                $"{CdaExcerpt.Ivvb11} 2026-11-30 The net asset value is that of the last portfolio, to the cent."],
            await system.QueryAsync<string>("select concat(Cnpj, ' ', ReferenceDate, ' ', RejectionReason) from portfolio.Portfolio order by Cnpj, ReferenceDate;"));
    }

    [Fact]
    public async Task An_empty_list_is_a_problem_and_changes_nothing()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11);
        await ImportAsync(system);
        var before = await CountRowsAsync(system);

        await system.ExecuteAsync("delete dbo.FundList;");
        Assert.False(await ImportAsync(system));

        Assert.Equal(before, await CountRowsAsync(system));
    }

    [Fact]
    public async Task The_identity_of_the_ingestion_needs_only_its_role()
    {
        var system = await CreateAsync(CdaExcerpt.Ivvb11);
        await system.UseRoleAsync("ingestion_writer");

        Assert.True(await ImportAsync(system));

        Assert.Single(await PortfoliosAsync(system));
    }

    private async Task<IngestionSystem> CreateAsync(params string[] fundList)
    {
        var system = await IngestionSystem.CreateAsync(containers);
        Assert.True(await system.RunAsync("migrate"));
        system.PublishExcerpt();
        foreach (var cnpj in fundList)
        {
            await system.AddFundAsync(cnpj);
        }

        return system;
    }

    private static async Task<bool> ImportAsync(IngestionSystem system) =>
        await system.RunAsync<DownloadSourceFilesHandler>() & await system.RunAsync<ImportPortfoliosHandler>();

    private static Task<IReadOnlyList<string>> PortfoliosAsync(IngestionSystem system) =>
        system.QueryAsync<string>("select concat(Cnpj, ' ', Version, ' ', Status) from portfolio.Portfolio order by Cnpj, Version;");

    private static async Task<int> CountRowsAsync(IngestionSystem system) => (await system.QueryAsync<int>(
        """
        select (select count(*) from portfolio.Portfolio) + (select count(*) from portfolio.Holding)
            + (select count(*) from portfolio.DeclaredAsset) + (select count(*) from ingestion.SourceFile);
        """)).Single();
}
