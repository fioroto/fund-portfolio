using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>One line of any of the position files, all brought to the same format.</summary>
internal sealed record CdaLine
{
    public required Cnpj Fund { get; init; }

    public required Application Application { get; init; }

    /// <summary>TP_ATIVO, such as "Ação ordinária". Empty in some lines of ETFs.</summary>
    public string SecurityType { get; init; } = string.Empty;

    public decimal? Quantity { get; init; }

    public decimal MarketValue { get; init; }

    public string? Code { get; init; }

    public string? Description { get; init; }

    public string? Isin { get; init; }

    /// <summary>Who issued the asset, or which fund the quota belongs to.</summary>
    public Cnpj? IssuerCnpj { get; init; }

    public string? IssuerName { get; init; }

    public DateOnly? StartDate { get; init; }

    public DateOnly? MaturityDate { get; init; }

    public string? IndexCode { get; init; }

    public decimal? IndexPercentage { get; init; }

    public decimal? Spread { get; init; }

    public decimal? FixedRate { get; init; }

    public string? Country { get; init; }
}
