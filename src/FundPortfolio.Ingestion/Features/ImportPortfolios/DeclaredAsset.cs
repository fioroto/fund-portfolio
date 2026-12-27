using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>What one or more funds say about an asset. Choosing the name on the screen is up to another slice.</summary>
internal sealed record DeclaredAsset(
    AssetKey AssetKey,
    AssetType AssetType,
    string? SecurityType,
    string? AssetCode,
    string? DeclaredName)
{
    public string? Isin { get; init; }

    public Cnpj? IssuerCnpj { get; init; }

    public string? IssuerName { get; init; }

    public DateOnly? StartDate { get; init; }

    public DateOnly? MaturityDate { get; init; }

    public string? IndexCode { get; init; }

    public decimal? IndexPercentage { get; init; }

    public decimal? Spread { get; init; }

    public decimal? FixedRate { get; init; }

    public string? Country { get; init; }
}
