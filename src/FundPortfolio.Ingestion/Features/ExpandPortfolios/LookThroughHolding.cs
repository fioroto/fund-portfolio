using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

/// <summary>All that a portfolio has in an asset, directly and through funds.</summary>
/// <param name="AssetKey">Which asset it is.</param>
/// <param name="Kind">How it enters the portfolio.</param>
/// <param name="Quantity">Null when part of it is inside another fund.</param>
/// <param name="MarketValue">In reais. Zero for a future whose adjustment of the day is already in the cash.</param>
/// <param name="Weight">Null for a derivative.</param>
internal sealed record LookThroughHolding(AssetKey AssetKey, HoldingKind Kind, decimal? Quantity, decimal MarketValue, decimal? Weight);
