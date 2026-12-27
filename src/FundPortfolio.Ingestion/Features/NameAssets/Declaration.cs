using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>
/// What some funds say about an asset, word for word, with the last month in which one of them said so and how many
/// did, added over the months.
/// </summary>
internal sealed record Declaration(
    AssetKey AssetKey,
    AssetType AssetType,
    string? SecurityType,
    string? AssetCode,
    string? Isin,
    string? DeclaredName,
    Cnpj? IssuerCnpj,
    string? IssuerName,
    DateOnly? MaturityDate,
    string? IndexCode,
    decimal? IndexPercentage,
    decimal? Spread,
    decimal? FixedRate,
    string? Country,
    DateOnly LastReferenceDate,
    int FundCount);
