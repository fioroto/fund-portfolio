namespace FundPortfolio.Api.Contract;

/// <summary>How an asset enters the portfolio.</summary>
public enum HoldingKind
{
    /// <summary>It adds up.</summary>
    Asset,

    /// <summary>It subtracts.</summary>
    Liability,

    /// <summary>It stays out of the sum, and has no weight.</summary>
    Derivative,
}
