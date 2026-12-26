using FundPortfolio.Ingestion.Shared.Execution;
using FundPortfolio.Ingestion.Shared.SourceFiles;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>
/// Reads each month that changed, or that was read with another list of funds, and stores the portfolios of the
/// funds on the list and of the funds inside them.
/// </summary>
internal sealed partial class ImportPortfoliosHandler(
    SourceFileCatalog files,
    ImportPortfoliosStore store,
    IOptions<ImportPortfoliosOptions> options,
    ILogger<ImportPortfoliosHandler> logger) : IFeatureHandler
{
    public async Task<FeatureResult> HandleAsync(CancellationToken cancellationToken)
    {
        var fundList = await store.ReadFundListAsync(cancellationToken);
        if (fundList.Funds.Count == 0)
        {
            // Without this, a wrong table or a failed load of the list would look like a day without news, forever.
            return new FeatureResult(0, 0) { Failures = ["The list of funds is empty."] };
        }

        var fundListHash = fundList.ComputeHash();
        var result = new FeatureResult(0, 0);
        var failures = new List<string>();
        foreach (var file in await files.GetLatestAsync(SourceFileKind.Portfolios, cancellationToken))
        {
            if (file.Status == SourceFileStatus.Imported && file.FundListHash == fundListHash && !options.Value.RereadAll)
            {
                continue;
            }

            try
            {
                var imported = await ImportAsync(file, fundList, fundListHash, cancellationToken);
                result = new FeatureResult(result.Read + imported.Read, result.Written + imported.Written, result.Rejected + imported.Rejected);
            }
            catch (InvalidDataException exception)
            {
                // The API keeps the portfolios of the previous version, and CVM is asked for the file again.
                await files.MarkRejectedAsync(file, exception.Message, cancellationToken);
                failures.Add($"{file.FileName} was rejected: {exception.Message}");
            }
        }

        return result with { Failures = failures };
    }

    private async Task<FeatureResult> ImportAsync(
        SourceFile file, FundList fundList, string fundListHash, CancellationToken cancellationToken)
    {
        await using var content = await files.OpenAsync(file, cancellationToken);
        var month = CdaReader.Read(content, file.Period, fundList, options.Value);
        var lastNetAssetValues = await store.ReadLastNetAssetValuesAsync(month.ReferenceDate, cancellationToken);
        var portfolios = PortfolioChecker.CheckAll(month, lastNetAssetValues, options.Value);
        var rejected = portfolios.Count(portfolio => portfolio.RejectionReason is not null);
        var written = await store.SaveAsync(file, fundListHash, month, portfolios, cancellationToken);
        LogImported(logger, file.FileName, portfolios.Count, written, rejected);
        return new FeatureResult(portfolios.Count, written, rejected);
    }

    [LoggerMessage(LogLevel.Information, "{FileName}: {Portfolios} portfolios, {Changed} new or changed, {Rejected} rejected.")]
    private static partial void LogImported(ILogger logger, string fileName, int portfolios, int changed, int rejected);
}
