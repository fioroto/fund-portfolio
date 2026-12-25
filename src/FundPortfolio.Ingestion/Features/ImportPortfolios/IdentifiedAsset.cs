using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>What a line is about.</summary>
/// <param name="Key">The same in every fund and month, with a mark when the position is short.</param>
/// <param name="Type">What the line says that the asset is.</param>
/// <param name="Code">The code by which people know the asset, wherever the line had it.</param>
/// <param name="Name">The name as declared, without the codes and quantities that some managers add.</param>
internal sealed record IdentifiedAsset(AssetKey Key, AssetType Type, string? Code = null, string? Name = null);
