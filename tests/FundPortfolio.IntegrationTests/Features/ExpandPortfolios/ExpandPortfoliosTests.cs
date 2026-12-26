using System.Globalization;
using FundPortfolio.Ingestion.Features.DownloadSourceFiles;
using FundPortfolio.Ingestion.Features.ExpandPortfolios;
using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.IntegrationTests.Infrastructure;
using FundPortfolio.Tests.Support;

namespace FundPortfolio.IntegrationTests.Features.ExpandPortfolios;

public sealed class ExpandPortfoliosTests(Containers containers)
{
    private const string November = "cda_fi_202611.zip";

    [Fact]
    public async Task A_feeder_shows_what_its_master_holds()
    {
        var system = await CreateAsync();
        await system.UseRoleAsync("ingestion_writer");

        Assert.True(await ExpandAsync(system));

        // The cash fund is held by both, and is not in the file.
        var weights = (await system.QueryAsync<(string AssetKey, decimal Weight)>("select AssetKey, Weight from portfolio.LookThroughHolding;"))
            .ToDictionary(row => row.AssetKey, row => Math.Round(row.Weight, 2));
        Assert.Equal((47.26m, 1.65m), (weights["FUND|09215250000113"], weights["EQUITY|PETR4"]));
        Assert.DoesNotContain($"FUND|{CdaExcerpt.MasterFund}", weights.Keys);
        Assert.Equal([CdaExcerpt.FeederFund], await system.QueryAsync<string>(
            "select portfolio.Cnpj from portfolio.LookThroughPortfolio as lookThrough join portfolio.Portfolio as portfolio on portfolio.PortfolioId = lookThrough.PortfolioId;"));
        Assert.Equal([100m], await system.QueryAsync<decimal>(
            """
            select sum(holding.Weight) + max(lookThrough.HiddenPercentage) + max(lookThrough.UndetailedPercentage)
            from portfolio.LookThroughPortfolio as lookThrough
            join portfolio.LookThroughHolding as holding on holding.LookThroughPortfolioId = lookThrough.LookThroughPortfolioId;
            """));
    }

    [Fact]
    public async Task Running_again_writes_nothing()
    {
        var system = await CreateAsync();
        await ExpandAsync(system);

        Assert.True(await ExpandAsync(system));

        Assert.Equal([1], await system.QueryAsync<int>("select count(*) from portfolio.LookThroughPortfolio;"));
    }

    [Fact]
    public async Task A_correction_in_the_master_opens_the_feeder_again()
    {
        var system = await CreateAsync();
        await ExpandAsync(system);

        system.Cvm.Publish(November, CdaExcerpt.Load().Replace(";2831891.00;", ";2831991.00;").ToZip());
        Assert.True(await ExpandAsync(system));

        Assert.Equal(["1 435205.13", "1 435220.50"], await system.QueryAsync<string>(
            """
            select concat(portfolio.Version, ' ', holding.MarketValue)
            from portfolio.LookThroughPortfolio as lookThrough
            join portfolio.Portfolio as portfolio on portfolio.PortfolioId = lookThrough.PortfolioId
            join portfolio.LookThroughHolding as holding on holding.LookThroughPortfolioId = lookThrough.LookThroughPortfolioId
            where holding.AssetKey = 'EQUITY|PETR4'
            order by lookThrough.LookThroughPortfolioId;
            """));
    }

    [Fact]
    public async Task A_master_that_stops_adding_up_is_no_longer_opened()
    {
        var system = await CreateAsync();
        await ExpandAsync(system);

        system.Cvm.Publish(November, CdaExcerpt.Load().Replace("80340631.35", "8034063.13").ToZip());
        Assert.True(await ExpandAsync(system));

        Assert.Equal(["1 Valid", "2 Rejected"], await system.QueryAsync<string>(
            "select concat(Version, ' ', Status) from portfolio.Portfolio where Cnpj = @cnpj order by Version;", new { cnpj = CdaExcerpt.MasterFund }));
        Assert.Equal([$"FUND|{CdaExcerpt.MasterFund}"], await system.QueryAsync<string>(
            "select top (1) AssetKey from portfolio.LookThroughHolding order by LookThroughPortfolioId desc, SortOrder;"));
    }

    [Fact]
    public async Task A_late_master_leaves_the_feeder_unavailable_until_it_delivers()
    {
        var system = await CreateAsync();
        system.Settings["DownloadSourceFiles:MonthsToKeepUpToDate"] = "3";
        foreach (var month in new[] { new DateOnly(2026, 9, 30), new DateOnly(2026, 10, 31) })
        {
            system.Cvm.Publish($"cda_fi_{month.ToString("yyyyMM", CultureInfo.InvariantCulture)}.zip", CdaExcerpt.Load().MoveTo(month).ToZip());
        }

        system.Cvm.Publish(November, CdaExcerpt.Load().RemoveFund(CdaExcerpt.MasterFund).ToZip());
        Assert.True(await ExpandAsync(system));
        Assert.Equal(["2026-09-30 0.000000", "2026-10-31 0.000000", "2026-11-30 99.489798"], await UnavailableAsync(system));

        system.Cvm.Publish(November, CdaExcerpt.Load().ToZip());
        Assert.True(await ExpandAsync(system));
        Assert.Equal("2026-11-30 0.000000", (await UnavailableAsync(system))[^1]);
    }

    private static Task<IReadOnlyList<string>> UnavailableAsync(IngestionSystem system) => system.QueryAsync<string>(
        """
        select concat(portfolio.ReferenceDate, ' ', lookThrough.UnavailablePercentage)
        from portfolio.LookThroughPortfolio as lookThrough
        join portfolio.Portfolio as portfolio on portfolio.PortfolioId = lookThrough.PortfolioId
        order by lookThrough.LookThroughPortfolioId;
        """);

    private async Task<IngestionSystem> CreateAsync()
    {
        var system = await IngestionSystem.CreateAsync(containers);
        Assert.True(await system.RunAsync("migrate"));
        system.PublishExcerpt();
        await system.AddFundAsync(CdaExcerpt.FeederFund);
        return system;
    }

    private static async Task<bool> ExpandAsync(IngestionSystem system) =>
        await system.RunAsync<DownloadSourceFilesHandler>()
        & await system.RunAsync<ImportPortfoliosHandler>()
        & await system.RunAsync<ExpandPortfoliosHandler>();
}
