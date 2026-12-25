using FundPortfolio.Ingestion.Shared.Execution;
using Microsoft.Extensions.Options;

namespace FundPortfolio.Ingestion.Features.PublishPortfolios;

/// <summary>Decides what the API shows. Nothing that the other slices write reaches the screen before this one runs.</summary>
internal sealed class PublishPortfoliosHandler(PublishPortfoliosStore store, IOptions<PublishPortfoliosOptions> options) : IFeatureHandler
{
    public async Task<FeatureResult> HandleAsync(CancellationToken cancellationToken)
    {
        var candidates = await store.ReadCandidatesAsync(cancellationToken);
        var publications = PublicationSelector.Select(candidates, options.Value);
        var changed = await store.SaveAsync(publications, cancellationToken);
        var months = candidates.DistinctBy(candidate => (candidate.Cnpj, candidate.ReferenceDate)).Count();
        return new FeatureResult(months, changed, Rejected: months - publications.Count);
    }
}
