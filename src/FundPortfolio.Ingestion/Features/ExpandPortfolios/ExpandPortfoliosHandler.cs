using FundPortfolio.Ingestion.Shared.Execution;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

/// <summary>
/// Opens the funds inside the portfolios of the list. Every month is opened again in every run, because a fund that
/// delivers late, or that stops hiding, changes the portfolios of all that invest in it. Only what changed is stored.
/// </summary>
internal sealed partial class ExpandPortfoliosHandler(
    ExpandPortfoliosStore store, IOptions<ExpandPortfoliosOptions> options, ILogger<ExpandPortfoliosHandler> logger) : IFeatureHandler
{
    public async Task<FeatureResult> HandleAsync(CancellationToken cancellationToken)
    {
        var result = new FeatureResult(0, 0);
        foreach (var referenceDate in await store.GetMonthsAsync(cancellationToken))
        {
            var month = await store.ReadAsync(referenceDate, cancellationToken);
            var portfolios = month.Portfolios.Values
                .Where(portfolio => portfolio.IsListed)
                .Select(portfolio => LookThroughExpander.Expand(portfolio.Cnpj, month, options.Value))
                .ToList();
            var tooDeep = portfolios.Count(portfolio => portfolio.ReachedMaxDepth);
            if (tooDeep > 0)
            {
                LogReachedMaxDepth(logger, referenceDate, tooDeep, options.Value.MaxDepth);
            }

            var changed = await store.SaveAsync(referenceDate, portfolios, cancellationToken);
            result = new FeatureResult(result.Read + portfolios.Count, result.Written + changed);
        }

        return result;
    }

    [LoggerMessage(LogLevel.Warning, "{ReferenceDate}: {Portfolios} portfolios still had funds to open at level {MaxDepth}.")]
    private static partial void LogReachedMaxDepth(ILogger logger, DateOnly referenceDate, int portfolios, int maxDepth);
}
