using FundPortfolio.Ingestion.Features.DownloadSourceFiles;
using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.Ingestion.Features.MatchIssuers;
using FundPortfolio.IntegrationTests.Infrastructure;
using FundPortfolio.Tests.Support;

namespace FundPortfolio.IntegrationTests.Features.MatchIssuers;

public sealed class MatchIssuersTests(Containers containers)
{
    private const string ReferenceForms = "fre_cia_aberta_2026.zip";

    [Fact]
    public async Task Links_the_codes_to_the_companies_and_changes_only_what_is_new()
    {
        var system = await CreateAsync();

        Assert.True(await RunAsync(system));

        Assert.Equal(
            ["BPAC BCO BTG PACTUAL S.A. Declared", "PFOR PRIO Forte S.A. Matched", "RENT Localiza Rent a Car S.A. Declared"],
            await IssuersAsync(system, "BPAC", "PFOR", "RENT"));
        Assert.Equal(["Imported"], await system.QueryAsync<string>("select distinct Status from ingestion.SourceFile;"));

        await system.ExecuteAsync("update portfolio.Issuer set LegalName = upper(LegalName), UpdatedAt = '2000-01-01' where IssuerCode = 'RENT';");
        await system.ExecuteAsync("update portfolio.Issuer set UpdatedAt = '2000-01-01' where IssuerCode = 'BPAC';");
        await system.ExecuteAsync("insert into portfolio.Issuer (IssuerCode, Cnpj, MatchSource) values ('ZZZZ', '00000000000000', 'Declared');");
        Assert.True(await system.RunAsync<MatchIssuersHandler>());

        // The name has its capital letters back, the unknown code is gone, and nothing touched the other row.
        Assert.Equal(["BPAC BCO BTG PACTUAL S.A. Declared", "RENT Localiza Rent a Car S.A. Declared"], await IssuersAsync(system, "BPAC", "RENT", "ZZZZ"));
        Assert.Equal(["BPAC"], await system.QueryAsync<string>("select IssuerCode from portfolio.Issuer where UpdatedAt = '2000-01-01';"));
    }

    [Fact]
    public async Task A_broken_file_gives_way_to_the_version_before_it()
    {
        var system = await CreateAsync();
        await RunAsync(system);

        system.Cvm.Publish(ReferenceForms, "<!DOCTYPE html>");
        Assert.True(await system.RunAsync<DownloadSourceFilesHandler>());
        Assert.False(await system.RunAsync<MatchIssuersHandler>());

        // Prio Forte only appears in the reference forms.
        Assert.Equal(["PFOR PRIO Forte S.A. Matched"], await IssuersAsync(system, "PFOR"));
        Assert.Equal(["Imported", "Rejected"], await system.QueryAsync<string>(
            "select Status from ingestion.SourceFile where FileName = @ReferenceForms order by Status;", new { ReferenceForms }));
    }

    private async Task<IngestionSystem> CreateAsync()
    {
        var system = await IngestionSystem.CreateAsync(containers);
        Assert.True(await system.RunAsync("migrate"));
        await system.AddFundAsync(CdaExcerpt.Bova11, "BOVA11");
        await system.AddFundAsync(CdaExcerpt.DebentureEtf);
        await system.UseRoleAsync("ingestion_writer");
        system.PublishExcerpt();
        return system;
    }

    private static async Task<bool> RunAsync(IngestionSystem system) =>
        await system.RunAsync<DownloadSourceFilesHandler>()
        & await system.RunAsync<ImportPortfoliosHandler>()
        & await system.RunAsync<MatchIssuersHandler>();

    private static Task<IReadOnlyList<string>> IssuersAsync(IngestionSystem system, params string[] codes) =>
        system.QueryAsync<string>(
            "select concat(IssuerCode collate database_default, ' ', LegalName, ' ', MatchSource) from portfolio.Issuer where IssuerCode in @codes order by IssuerCode;",
            new { codes });
}
