using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>Chooses whose portfolios are stored.</summary>
internal static class FollowedFunds
{
    /// <summary>
    /// The funds of the list and, level after level, the funds they invest in. An ETF inside a fund is shown as a
    /// single line, so it is only followed when it is on the list itself.
    /// </summary>
    public static IReadOnlySet<Cnpj> Find(
        IEnumerable<Cnpj> fundList,
        IReadOnlyDictionary<Cnpj, CdaFund> delivered,
        IEnumerable<(Cnpj Fund, Cnpj HeldFund)> heldFunds)
    {
        var heldBy = heldFunds.ToLookup(pair => pair.Fund, pair => pair.HeldFund);
        var followed = fundList.Where(delivered.ContainsKey).ToHashSet();
        var pending = new Queue<Cnpj>(followed);
        while (pending.TryDequeue(out var fund))
        {
            foreach (var held in heldBy[fund])
            {
                if (delivered.TryGetValue(held, out var heldFund) && !heldFund.IsEtf && followed.Add(held))
                {
                    pending.Enqueue(held);
                }
            }
        }

        return followed;
    }
}
