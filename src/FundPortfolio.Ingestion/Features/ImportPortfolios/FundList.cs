using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>The funds whose portfolios are wanted, with the code on the exchange of those that have one.</summary>
internal sealed record FundList(IReadOnlyDictionary<Cnpj, string?> Funds)
{
    /// <summary>
    /// Identifies the list. A file is read again when it was imported with another list, and that is how a new fund
    /// gets the months already stored.
    /// </summary>
    public string ComputeHash()
    {
        var hash = new ContentHash();
        foreach (var (cnpj, ticker) in Funds.OrderBy(fund => fund.Key.Value, StringComparer.Ordinal))
        {
            hash.AddLine(cnpj, ticker);
        }

        return hash.ToString();
    }
}
