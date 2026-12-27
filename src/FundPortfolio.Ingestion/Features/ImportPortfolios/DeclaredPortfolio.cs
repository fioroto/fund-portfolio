namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>Everything that the manager of one fund declared in the month.</summary>
internal sealed record DeclaredPortfolio(CdaFund Fund, DateOnly ReferenceDate)
{
    public List<Position> Positions { get; } = [];

    public List<CdaHiddenLine> HiddenLines { get; } = [];
}
