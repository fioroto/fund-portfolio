namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

/// <summary>What explains the fund to the investor.</summary>
internal enum Presentation
{
    /// <summary>The list of assets.</summary>
    Holdings,

    /// <summary>One asset, such as the foreign ETF that the fund buys to follow its index. The rest is small change.</summary>
    SingleAsset,

    /// <summary>Futures, for all of the fund or for part of it. They have no weight, and the list shows the money that guarantees them.</summary>
    Futures,

    /// <summary>Nothing: the file does not say which assets these are.</summary>
    Unidentified,
}
