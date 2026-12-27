using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>The assets that need a name, and what the database knows about them.</summary>
internal sealed record NamingInput(
    IReadOnlyList<HeldAsset> HeldAssets,
    IReadOnlyList<Declaration> Declarations,
    IReadOnlyList<CompanyCode> Companies,
    IReadOnlyList<KnownFund> Funds)
{
    public IReadOnlyList<NumberedAsset> NumberedAssets { get; init; } = [];
}

/// <summary>An asset that some portfolio holds.</summary>
internal sealed record HeldAsset(AssetKey AssetKey, bool HasName);

/// <summary>
/// An asset abroad that a fund declares only by the number that its administrator gives to it, and the ticker that went
/// with that number when the same fund held it in an earlier month.
/// </summary>
internal sealed record NumberedAsset(AssetKey AssetKey, AssetKey TickerKey);

/// <summary>The company behind the first four letters of a code, which either declared it or was deduced from the dates of a debenture.</summary>
internal sealed record CompanyCode(string IssuerCode, Cnpj Cnpj, string? TradeName, string? LegalName, string? Sector, bool IsDeclared);

/// <summary>A fund of the list, or one that delivers its portfolio at CVM. The name in the list wins over the one at CVM.</summary>
internal sealed record KnownFund(Cnpj Cnpj, string? Ticker, string? ListedName, string? CvmName, bool? IsEtf);
