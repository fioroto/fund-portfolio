using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

internal sealed record StoredHolding(int PortfolioId, AssetKey AssetKey, HoldingKind HoldingKind, decimal? Quantity, decimal MarketValue)
{
    /// <summary>The fund behind the quota, or null when the holding is something else.</summary>
    public Cnpj? HeldFund { get; } = HoldingKind == HoldingKind.Asset ? AssetKey.HeldFund : null;

    /// <summary>A future in the sum without quantity was closed during the month: only the adjustment of the day is left.</summary>
    public bool IsOpenFuture => AssetKey.IsFuture && (HoldingKind == HoldingKind.Derivative || Quantity is not null);
}
