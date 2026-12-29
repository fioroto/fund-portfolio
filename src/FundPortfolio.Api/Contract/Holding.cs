using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Api.Contract;

/// <summary>One line of the screen.</summary>
public sealed record Holding
{
    public required HoldingKind HoldingKind { get; init; }

    public required AssetType AssetType { get; init; }

    [MaxLength(60)]
    public string? AssetCode { get; init; }

    [MaxLength(12)]
    public string? Isin { get; init; }

    /// <summary>The main text of the line, such as "Banco do Brasil".</summary>
    [MaxLength(250)]
    public required string AssetName { get; init; }

    /// <summary>The smaller text of the line, such as "BBAS3, ação ordinária".</summary>
    [MaxLength(250)]
    public string? AssetDescription { get; init; }

    [MaxLength(150)]
    public string? Issuer { get; init; }

    [MaxLength(100)]
    public string? Sector { get; init; }

    public DateOnly? MaturityDate { get; init; }

    [MaxLength(60)]
    public string? Country { get; init; }

    /// <summary>The fund behind the quota.</summary>
    [RegularExpression(Portfolio.CnpjPattern)]
    public string? HeldFundCnpj { get; init; }

    public decimal? Quantity { get; init; }

    /// <summary>In reais. Negative for a liability.</summary>
    public required decimal MarketValue { get; init; }

    /// <summary>Percentage of the net asset value, from 0 to 100. Null for a derivative.</summary>
    public decimal? Weight { get; init; }
}
