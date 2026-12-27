namespace FundPortfolio.Ingestion.Shared;

/// <summary>How a holding enters the portfolio.</summary>
internal enum HoldingKind
{
    /// <summary>Adds to the net asset value.</summary>
    Asset,

    /// <summary>Subtracts from the net asset value: payables, short positions, written options.</summary>
    Liability,

    /// <summary>A future or swap declared by contract value: listed without weight and out of the sum.</summary>
    Derivative,
}
