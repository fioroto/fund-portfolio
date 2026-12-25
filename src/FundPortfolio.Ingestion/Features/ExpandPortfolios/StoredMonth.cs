using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

/// <summary>Everything known about a month.</summary>
/// <param name="Portfolios">The funds of the list and the funds inside them.</param>
/// <param name="LateFunds">
/// Funds that delivered in the two months before and not in this one yet. A single month says little: FIPs and FIDCs
/// deliver once per quarter.
/// </param>
internal sealed record StoredMonth(IReadOnlyDictionary<Cnpj, StoredPortfolio> Portfolios, IReadOnlySet<Cnpj> LateFunds);
