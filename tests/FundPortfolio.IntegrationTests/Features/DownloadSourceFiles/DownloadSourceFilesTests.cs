using System.Net;
using FundPortfolio.Ingestion.Features.DownloadSourceFiles;
using FundPortfolio.IntegrationTests.Infrastructure;

namespace FundPortfolio.IntegrationTests.Features.DownloadSourceFiles;

public sealed class DownloadSourceFilesTests(Containers containers)
{
    private const string Newest = "cda_fi_202611.zip";
    private const string Previous = "cda_fi_202610.zip";

    private static readonly string[] Files =
        [Newest, Previous, "cad_cia_aberta.csv", "fca_cia_aberta_2025.zip", "fca_cia_aberta_2026.zip", "fre_cia_aberta_2025.zip", "fre_cia_aberta_2026.zip"];

    [Fact]
    public async Task Downloads_everything_once_and_then_only_what_changed()
    {
        var system = await CreateAsync();

        Assert.True(await system.RunAsync<DownloadSourceFilesHandler>());
        Assert.Equal(Files, system.Cvm.Sent);

        system.Cvm.ForgetRequests();
        Assert.True(await system.RunAsync<DownloadSourceFilesHandler>());
        Assert.Empty(system.Cvm.Sent);
        Assert.Equal(Files.Length, system.Cvm.NotModifiedAnswers);

        system.Cvm.Publish(Newest, "second version");
        Assert.True(await system.RunAsync<DownloadSourceFilesHandler>());
        Assert.Equal([Newest], system.Cvm.Sent);
        Assert.Equal(2, await VersionsAsync(system, Newest));
    }

    [Fact]
    public async Task Tries_again_when_the_transfer_is_cut_or_the_server_fails()
    {
        var system = await CreateAsync();
        system.Cvm.CutNextTransfer(Newest);
        system.Cvm.FailNext(Previous, HttpStatusCode.ServiceUnavailable, times: 3);

        Assert.True(await system.RunAsync<DownloadSourceFilesHandler>());

        var sizes = await system.QueryAsync<long>("select SizeInBytes from ingestion.SourceFile where FileName = @Newest;", new { Newest });
        Assert.Equal([Newest.Length], sizes);
    }

    [Fact]
    public async Task One_file_with_problems_does_not_stop_the_others()
    {
        var system = await CreateAsync();
        system.Cvm.FailNext(Newest, HttpStatusCode.InternalServerError, times: 100);

        Assert.False(await system.RunAsync<DownloadSourceFilesHandler>());

        Assert.Equal(Files[1..], system.Cvm.Sent);
    }

    [Fact]
    public async Task Gives_up_after_three_files_without_an_answer_and_recovers_in_the_next_run()
    {
        var system = await CreateAsync();
        foreach (var file in Files[..3])
        {
            system.Cvm.FailNext(file, HttpStatusCode.BadGateway, times: 4);
        }

        Assert.False(await system.RunAsync<DownloadSourceFilesHandler>());
        Assert.Empty(system.Cvm.Sent);

        Assert.True(await system.RunAsync<DownloadSourceFilesHandler>());
        Assert.Equal(Files, system.Cvm.Sent);
    }

    [Fact]
    public async Task Only_the_newest_files_may_be_missing()
    {
        var system = await CreateAsync();
        system.Cvm.Remove(Newest);
        system.Cvm.Remove("fca_cia_aberta_2026.zip");
        Assert.True(await system.RunAsync<DownloadSourceFilesHandler>());

        system.Cvm.Remove(Previous);
        Assert.False(await system.RunAsync<DownloadSourceFilesHandler>());
    }

    [Fact]
    public async Task Asks_again_for_a_rejected_file_even_if_it_did_not_change()
    {
        var system = await CreateAsync();
        await system.RunAsync<DownloadSourceFilesHandler>();
        await system.ExecuteAsync("update ingestion.SourceFile set Status = 'Rejected', RejectionReason = 'test' where FileName = @Newest;", new { Newest });
        system.Cvm.ForgetRequests();

        Assert.True(await system.RunAsync<DownloadSourceFilesHandler>());

        Assert.Equal([Newest], system.Cvm.Sent);
        Assert.Equal(1, await VersionsAsync(system, Newest));
        Assert.Equal(["Downloaded"], await system.QueryAsync<string>("select Status from ingestion.SourceFile where FileName = @Newest;", new { Newest }));
    }

    /// <summary>Publishes seven small files, each holding its own name.</summary>
    private async Task<IngestionSystem> CreateAsync()
    {
        var system = await IngestionSystem.CreateAsync(containers);
        system.Settings["DownloadSourceFiles:MonthsToKeepUpToDate"] = "2";
        system.Settings["DownloadSourceFiles:FirstCompanyFormYear"] = "2025";
        system.Settings["DownloadSourceFiles:FirstReferenceFormYear"] = "2025";
        foreach (var file in Files)
        {
            system.Cvm.Publish(file, file);
        }

        await system.RunAsync("migrate");
        return system;
    }

    private static async Task<int> VersionsAsync(IngestionSystem system, string fileName) =>
        (await system.QueryAsync<int>("select count(*) from ingestion.SourceFile where FileName = @fileName;", new { fileName }))[0];
}
