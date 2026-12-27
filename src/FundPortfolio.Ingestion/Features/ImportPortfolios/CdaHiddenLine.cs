using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>Value that the manager hides, by group of positions, and the day on which CVM shows it.</summary>
internal sealed record CdaHiddenLine(Cnpj Fund, Application Application, decimal MarketValue, DateOnly? HiddenUntil);
