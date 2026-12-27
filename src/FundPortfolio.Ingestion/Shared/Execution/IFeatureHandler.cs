namespace FundPortfolio.Ingestion.Shared.Execution;

/// <summary>The single entry point of a slice.</summary>
internal interface IFeatureHandler
{
    Task<FeatureResult> HandleAsync(CancellationToken cancellationToken);
}
