using FundPortfolio.Ingestion.Features.DownloadSourceFiles;
using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.Ingestion.Features.MatchIssuers;
using FundPortfolio.Ingestion.Features.NameAssets;
using FundPortfolio.IntegrationTests.Infrastructure;
using FundPortfolio.Tests.Support;

namespace FundPortfolio.IntegrationTests.Features.NameAssets;

public sealed class NameAssetsTests(Containers containers)
{
    [Fact]
    public async Task Names_every_asset_of_the_portfolios()
    {
        var system = await CreateAsync();

        Assert.True(await RunAsync(system));

        Assert.Empty(await system.QueryAsync<string>("select AssetKey from portfolio.Holding except select AssetKey from portfolio.Asset;"));
        Assert.Equal(
            [
                "BOND|210100|2027-03-01 / Tesouro Selic 01/03/2027 / LFT / Tesouro Nacional",
                "DEBENTURE|RENTA5 / Debênture Localiza / RENTA5, vence em 11/08/2033 / Localiza",
                "EQUITY|PETR3 / Petrobras / PETR3, ação ordinária / Petrobras",
            ],
            await AssetsAsync(system, "EQUITY|PETR3", "BOND|210100|2027-03-01", "DEBENTURE|RENTA5"));
    }

    [Fact]
    public async Task Changes_only_the_names_that_are_different()
    {
        var system = await CreateAsync();
        await RunAsync(system);

        await system.ExecuteAsync("update portfolio.Asset set AssetName = upper(AssetName), UpdatedAt = '2000-01-01' where AssetKey = 'EQUITY|PETR3';");
        await system.ExecuteAsync("update portfolio.Asset set UpdatedAt = '2000-01-01' where AssetKey = 'DEBENTURE|RENTA5';");
        Assert.True(await system.RunAsync<NameAssetsHandler>());

        Assert.Equal(["EQUITY|PETR3 / Petrobras / PETR3, ação ordinária / Petrobras"], await AssetsAsync(system, "EQUITY|PETR3"));
        Assert.Equal(["DEBENTURE|RENTA5"], await system.QueryAsync<string>("select AssetKey from portfolio.Asset where UpdatedAt = '2000-01-01';"));
    }

    [Fact]
    public async Task An_asset_that_nobody_declares_any_more_keeps_its_name()
    {
        var system = await CreateAsync();
        await RunAsync(system);

        await system.ExecuteAsync("delete portfolio.DeclaredAsset where AssetKey = 'DEBENTURE|RENTA5';");
        Assert.True(await system.RunAsync<NameAssetsHandler>());

        Assert.Equal(["DEBENTURE|RENTA5 / Debênture Localiza / RENTA5, vence em 11/08/2033 / Localiza"], await AssetsAsync(system, "DEBENTURE|RENTA5"));
    }

    [Fact]
    public async Task The_name_in_the_list_of_funds_wins_over_the_one_at_CVM()
    {
        var system = await CreateAsync();
        await RunAsync(system);
        var key = $"FUND|{CdaExcerpt.MasterFund}";
        var before = Assert.Single(await AssetsAsync(system, key));

        await system.AddFundAsync(CdaExcerpt.MasterFund, name: "Nome da Lista");
        Assert.True(await system.RunAsync<NameAssetsHandler>());

        Assert.DoesNotContain("Nome da Lista", before, StringComparison.Ordinal);
        Assert.StartsWith($"{key} / Nome da Lista", Assert.Single(await AssetsAsync(system, key)), StringComparison.Ordinal);
    }

    private async Task<IngestionSystem> CreateAsync()
    {
        var system = await IngestionSystem.CreateAsync(containers);
        Assert.True(await system.RunAsync("migrate"));
        await system.AddFundAsync(CdaExcerpt.Bova11, "BOVA11");
        await system.AddFundAsync(CdaExcerpt.ShortTreasuryEtf);
        await system.AddFundAsync(CdaExcerpt.DebentureEtf);
        await system.AddFundAsync(CdaExcerpt.FeederFund);
        await system.UseRoleAsync("ingestion_writer");
        system.PublishExcerpt();
        return system;
    }

    private static async Task<bool> RunAsync(IngestionSystem system) =>
        await system.RunAsync<DownloadSourceFilesHandler>()
        & await system.RunAsync<ImportPortfoliosHandler>()
        & await system.RunAsync<MatchIssuersHandler>()
        & await system.RunAsync<NameAssetsHandler>();

    private static Task<IReadOnlyList<string>> AssetsAsync(IngestionSystem system, params string[] keys) =>
        system.QueryAsync<string>(
            """
            select concat_ws(' / ', AssetKey collate database_default, AssetName, AssetDescription, Issuer)
            from portfolio.Asset
            where AssetKey in @keys
            order by AssetKey;
            """,
            new { keys });
}
