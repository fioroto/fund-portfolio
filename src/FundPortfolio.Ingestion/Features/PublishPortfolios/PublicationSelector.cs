namespace FundPortfolio.Ingestion.Features.PublishPortfolios;

/// <summary>
/// Chooses the last good month of each fund. The newest version of a month decides for it: what the manager hid or
/// broke after a good delivery is no longer at CVM, and has to leave the screen.
/// </summary>
internal static class PublicationSelector
{
    public static IReadOnlyList<Publication> Select(IEnumerable<Candidate> candidates, PublishPortfoliosOptions options)
    {
        var goodMonths = candidates
            .Where(candidate => candidate.HasAllNames)
            .GroupBy(candidate => (candidate.Cnpj, candidate.ReferenceDate))
            .Select(month => month.MaxBy(candidate => (candidate.Version, candidate.LookThroughPortfolioId))!)
            .Where(version => version.LookThroughPortfolioId is not null && version.UnavailablePercentage <= options.MaxUnavailable * 100);
        return
        [
            .. from version in goodMonths
               group version by version.Cnpj into fund
               let currentMonth = fund.Max(version => version.ReferenceDate)
               from version in fund
               select new Publication
               {
                   Cnpj = version.Cnpj,
                   ReferenceDate = version.ReferenceDate,
                   PortfolioId = version.PortfolioId,
                   LookThroughPortfolioId = version.LookThroughPortfolioId!.Value,
                   IsCurrent = version.ReferenceDate == currentMonth,
                   DisplayUntil = EndOfMonth(version.ReferenceDate.AddMonths(version.IsEtf ? options.MaxEtfAgeInMonths : options.MaxFundAgeInMonths)),
               },
        ];
    }

    private static DateOnly EndOfMonth(DateOnly date) => new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
}
