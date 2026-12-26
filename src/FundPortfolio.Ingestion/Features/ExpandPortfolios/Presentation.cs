namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

/// <summary>What explains the fund to the investor.</summary>
internal enum Presentation
{
    /// <summary>The list of assets.</summary>
    Holdings,

    /// <summary>One asset, such as the foreign ETF that the fund buys to follow its index. The rest is small change.</summary>
    SingleAsset,

    /// <summary>Futures, which have no weight. The list only has the money that guarantees them.</summary>
    Futures,
}
