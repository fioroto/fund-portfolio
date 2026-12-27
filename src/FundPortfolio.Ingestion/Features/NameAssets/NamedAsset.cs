using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>How an asset appears on the screen: the name in the main line and the description in the line below it.</summary>
internal sealed record NamedAsset(AssetKey AssetKey, AssetType AssetType, string AssetName, string? AssetDescription = null)
{
    public string? AssetCode { get; init; }

    public string? Isin { get; init; }

    /// <summary>The same text in every asset of the same company, so that the API can add them up.</summary>
    public string? Issuer { get; init; }

    public string? Sector { get; init; }

    public DateOnly? MaturityDate { get; init; }

    public string? Country { get; init; }

    public Cnpj? HeldFundCnpj { get; init; }

    /// <summary>False when the file says neither the name of the asset nor who issued it.</summary>
    public bool IsIdentified { get; init; } = true;
}
