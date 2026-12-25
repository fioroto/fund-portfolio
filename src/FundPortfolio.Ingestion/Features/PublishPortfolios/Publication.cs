using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.PublishPortfolios;

/// <summary>The version that the API shows for a fund and month. Only the current month goes on the screen: the others are history.</summary>
internal sealed record Publication(Cnpj Cnpj, DateOnly ReferenceDate, int PortfolioId, int LookThroughPortfolioId, bool IsCurrent);
