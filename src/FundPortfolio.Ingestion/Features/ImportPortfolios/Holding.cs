using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>All the positions of a portfolio in the same asset.</summary>
internal sealed record Holding(AssetKey AssetKey, HoldingKind Kind, decimal? Quantity, decimal MarketValue, decimal? Weight);
