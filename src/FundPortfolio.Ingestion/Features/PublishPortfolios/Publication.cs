using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.PublishPortfolios;

/// <summary>The version that the API shows for a fund and month. Only the current month goes on the screen: the others are history.</summary>
internal sealed record Publication
{
    public required Cnpj Cnpj { get; init; }

    public required DateOnly ReferenceDate { get; init; }

    public required int PortfolioId { get; init; }

    public required int LookThroughPortfolioId { get; init; }

    public required bool IsCurrent { get; init; }

    /// <summary>The last day on the screen. The views check it, so an old portfolio leaves even if the program stops running.</summary>
    public required DateOnly DisplayUntil { get; init; }
}
