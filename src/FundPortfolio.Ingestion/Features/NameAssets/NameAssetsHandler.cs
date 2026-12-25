using FundPortfolio.Ingestion.Shared.Execution;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>
/// Gives every asset a name. Starts from zero in every run: one more month of declarations, or a company that
/// changes its name at CVM, may change the best name for an asset of any month.
/// </summary>
internal sealed class NameAssetsHandler(NameAssetsStore store) : IFeatureHandler
{
    public async Task<FeatureResult> HandleAsync(CancellationToken cancellationToken)
    {
        var input = await store.ReadAsync(cancellationToken);
        var assets = AssetNameBuilder.Build(input);
        var changed = await store.SaveAsync(assets, cancellationToken);
        return new FeatureResult(input.HeldAssets.Count, changed);
    }
}
