namespace FundPortfolio.Ingestion.Features.PublishPortfolios;

/// <summary>
/// Chooses the last good version of each month, and the last good month of each fund. A version that cannot be
/// published does not take the place of the one before it.
/// </summary>
internal static class PublicationSelector
{
    public static IReadOnlyList<Publication> Select(IEnumerable<Candidate> candidates, PublishPortfoliosOptions options)
    {
        var lastGoodVersions = candidates
            .Where(candidate => candidate.HasAllNames && candidate.UnavailablePercentage <= options.MaxUnavailable * 100)
            .GroupBy(candidate => (candidate.Cnpj, candidate.ReferenceDate))
            .Select(month => month.MaxBy(candidate => (candidate.Version, candidate.LookThroughPortfolioId))!);
        return
        [
            .. from version in lastGoodVersions
               group version by version.Cnpj into fund
               let currentMonth = fund.Max(version => version.ReferenceDate)
               from version in fund
               select new Publication(
                   version.Cnpj, version.ReferenceDate, version.PortfolioId, version.LookThroughPortfolioId, version.ReferenceDate == currentMonth),
        ];
    }
}
