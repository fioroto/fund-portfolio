using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>A fund that delivered its portfolio in the month.</summary>
internal sealed record CdaFund(Cnpj Cnpj, string Name, decimal NetAssetValue, bool IsEtf);
