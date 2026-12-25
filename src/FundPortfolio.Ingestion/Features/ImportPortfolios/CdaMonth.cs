namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>What the zip of one month says about the funds that are followed and about the assets they hold.</summary>
internal sealed record CdaMonth(
    DateOnly ReferenceDate,
    IReadOnlyList<DeclaredPortfolio> Portfolios,
    IReadOnlyList<(DeclaredAsset Asset, int FundCount)> Assets,
    SharePrices SharePrices);
