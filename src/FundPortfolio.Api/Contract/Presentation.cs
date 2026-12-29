namespace FundPortfolio.Api.Contract;

/// <summary>What explains the fund to the investor.</summary>
public enum Presentation
{
    /// <summary>The list of assets.</summary>
    Holdings,

    /// <summary>One asset. The rest is small change.</summary>
    SingleAsset,

    /// <summary>Futures, which have no weight. The list shows the money that guarantees them.</summary>
    Futures,

    /// <summary>Nothing: nobody told which assets these are.</summary>
    Unidentified,
}
