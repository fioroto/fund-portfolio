using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

/// <summary>The last good portfolio of a fund in the month, as the manager declared it. The percentages go from 0 to 100.</summary>
internal sealed record StoredPortfolio(
    int PortfolioId,
    Cnpj Cnpj,
    bool IsEtf,
    bool IsListed,
    decimal NetAssetValue,
    decimal HiddenPercentage,
    decimal GrossHiddenPercentage,
    DateOnly? HiddenUntil)
{
    public IReadOnlyList<StoredHolding> Holdings { get; init; } = [];
}
