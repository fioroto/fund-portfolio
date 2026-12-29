namespace FundPortfolio.Api.Contract;

/// <summary>Why the portfolio of a month is not released.</summary>
public enum BlockReason
{
    /// <summary>The manager hides too much, in the fund or in one inside it.</summary>
    Hidden,

    /// <summary>The portfolio fails the checks.</summary>
    Rejected,

    /// <summary>The fund, or one inside it, is late.</summary>
    NotDelivered,
}
