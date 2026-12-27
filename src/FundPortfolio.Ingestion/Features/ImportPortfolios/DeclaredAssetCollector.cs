using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>Gathers what the funds say about each asset, counting how many of them say the same.</summary>
internal sealed class DeclaredAssetCollector
{
    private readonly Dictionary<DeclaredAsset, HashSet<Cnpj>> _declarations = [];

    public void Add(CdaLine line, IdentifiedAsset asset)
    {
        if (Describe(line, asset) is not { } declaration)
        {
            return;
        }

        if (!_declarations.TryGetValue(declaration, out var declaredBy))
        {
            _declarations[declaration] = declaredBy = [];
        }

        declaredBy.Add(line.Fund);
    }

    /// <summary>
    /// The declarations about the assets that the stored portfolios hold, and about every share, debenture and
    /// foreign ticker: the more funds describe them, the better the name and the company that come out of it.
    /// </summary>
    public IEnumerable<(DeclaredAsset Asset, int FundCount)> Select(IReadOnlySet<AssetKey> heldAssets, KnownAssets knownAssets) =>
        from declaration in _declarations
        let declared = declaration.Key
        let asset = declared with { AssetKey = knownAssets.Identify(new IdentifiedAsset(declared.AssetKey, declared.AssetType, declared.AssetCode)).Key }
        where heldAssets.Contains(asset.AssetKey)
            || asset is { AssetCode: not null, AssetType: AssetType.Stock or AssetType.Unit or AssetType.Bdr or AssetType.Debenture or AssetType.Foreign }
        select (asset, declaration.Value.Count);

    /// <summary>Keeps only the columns that mean something for the type, so that equal declarations are counted together.</summary>
    private static DeclaredAsset? Describe(CdaLine line, IdentifiedAsset asset)
    {
        var declaration = new DeclaredAsset(
            asset.Key.Underlying,
            asset.Type,
            line.SecurityType.Length > 0 ? line.SecurityType : null,
            asset.Code,
            asset.Name)
        {
            Isin = line.Isin,
        };

        return asset.Type switch
        {
            // A single line of the screen for every fund: nothing to describe.
            AssetType.Repo or AssetType.Cash or AssetType.Receivable or AssetType.Payable => null,
            AssetType.Fund or AssetType.Etf => declaration,
            AssetType.Stock or AssetType.Unit or AssetType.Bdr or AssetType.SubscriptionRight => declaration with
            {
                IssuerCnpj = line.IssuerCnpj,
                IssuerName = line.IssuerName,
            },
            AssetType.Foreign => declaration with { MaturityDate = line.MaturityDate, Country = line.Country },
            _ => declaration with
            {
                IssuerCnpj = line.IssuerCnpj,
                IssuerName = line.IssuerName,
                StartDate = asset.Type == AssetType.Debenture ? line.StartDate : null,
                MaturityDate = line.MaturityDate,
                IndexCode = line.IndexCode,
                IndexPercentage = line.IndexPercentage,
                Spread = line.Spread,
                FixedRate = line.FixedRate,
            },
        };
    }
}
