using FundPortfolio.Ingestion.Shared.Execution;
using FundPortfolio.Ingestion.Shared.SourceFiles;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;

namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

/// <summary>
/// Asks CVM what changed and stores the new versions as they came. It compares with what is already stored, so a
/// day without running is recovered by the next one.
/// </summary>
internal sealed partial class DownloadSourceFilesHandler(
    CvmClient cvm,
    SourceFileStorage storage,
    DownloadSourceFilesStore store,
    IOptions<DownloadSourceFilesOptions> options,
    TimeProvider timeProvider,
    ILogger<DownloadSourceFilesHandler> logger) : IFeatureHandler
{
    /// <summary>After this many files in a row without an answer, CVM is down and the rest waits for the next run.</summary>
    private const int MaxUnansweredFiles = 3;

    public async Task<FeatureResult> HandleAsync(CancellationToken cancellationToken)
    {
        await storage.EnsureContainerAsync(cancellationToken);
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var expectedFiles = ExpectedFileList.Build(today, options.Value);
        var knownVersions = await store.ReadKnownVersionsAsync(cancellationToken);
        var failures = new List<string>();
        var stored = 0;
        var unanswered = 0;
        foreach (var file in expectedFiles)
        {
            try
            {
                stored += await DownloadAsync(file, knownVersions.GetValueOrDefault(file.FileName), cancellationToken) ? 1 : 0;
                unanswered = 0;
            }
            catch (FileNotFoundException exception)
            {
                failures.Add(exception.Message);
            }
            catch (Exception exception) when (exception is HttpRequestException or ExecutionRejectedException)
            {
                failures.Add($"{file.FileName} could not be downloaded: {exception.Message}");
                if (++unanswered == MaxUnansweredFiles)
                {
                    failures.Add("CVM is not answering. The remaining files were left for the next run.");
                    break;
                }
            }
        }

        return new FeatureResult(expectedFiles.Count, stored) { Failures = failures };
    }

    /// <summary>Returns whether there was a new version.</summary>
    private async Task<bool> DownloadAsync(ExpectedFile file, KnownVersion? known, CancellationToken cancellationToken)
    {
        var response = await cvm.GetAsync(file.RelativePath, known?.ETag, cancellationToken);
        if (ReferenceEquals(response, CvmResponse.NotModified))
        {
            return false;
        }

        if (ReferenceEquals(response, CvmResponse.NotFound))
        {
            return file.MayBeMissing ? false : throw new FileNotFoundException($"CVM does not have {file.RelativePath}.");
        }

        var version = NewVersion.Create(file, response);
        if (version.ContentHash == known?.ContentHash)
        {
            await store.UpdateStampAsync(version, cancellationToken);
            return false;
        }

        await storage.SaveAsync(version.BlobName, response.Content, cancellationToken);
        await store.SaveAsync(version, cancellationToken);
        LogStored(logger, version.FileName, version.SizeInBytes / 1e6);
        return true;
    }

    [LoggerMessage(LogLevel.Information, "Stored a new version of {FileName} ({Megabytes:F1} MB).")]
    private static partial void LogStored(ILogger logger, string fileName, double megabytes);
}
