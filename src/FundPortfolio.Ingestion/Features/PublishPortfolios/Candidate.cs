using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.PublishPortfolios;

/// <summary>One version of the portfolio of a fund in a month, with the funds inside it opened.</summary>
internal sealed record Candidate
{
    public required Cnpj Cnpj { get; init; }

    public required bool IsEtf { get; init; }

    public required DateOnly ReferenceDate { get; init; }

    public required int PortfolioId { get; init; }

    /// <summary>Grows when the manager corrects the portfolio, or when a new rule reads it in another way.</summary>
    public required int Version { get; init; }

    /// <summary>Grows when something changes in the funds inside the portfolio. Null when the portfolio was rejected.</summary>
    public required int? LookThroughPortfolioId { get; init; }

    /// <summary>What the investor cannot see, from 0 to 100.</summary>
    public required decimal UnavailablePercentage { get; init; }

    /// <summary>Whether every asset already has a name. The views leave out the assets that do not.</summary>
    public required bool HasAllNames { get; init; }
}
