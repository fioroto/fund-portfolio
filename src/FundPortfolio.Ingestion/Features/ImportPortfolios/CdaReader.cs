using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>Reads the monthly zip of CVM: the funds of the list, the funds inside them, and their assets.</summary>
internal static class CdaReader
{
    /// <exception cref="InvalidDataException">The zip is damaged or is not in the expected format.</exception>
    public static CdaMonth Read(Stream content, string period, FundList fundList, ImportPortfoliosOptions options)
    {
        using var archive = CdaArchive.Open(content, period);
        var heldFunds = archive.ReadHeldFunds().ToList();
        var followed = FollowedFunds.Find(fundList.Funds.Keys, archive.Funds, heldFunds);
        var classifier = new AssetClassifier(archive.Funds, heldFunds.Select(pair => pair.HeldFund).ToHashSet());
        var portfolios = followed.ToDictionary(cnpj => cnpj, cnpj => new DeclaredPortfolio(archive.Funds[cnpj], archive.ReferenceDate));
        var assets = new DeclaredAssetCollector();
        var knownAssets = new KnownAssets(fundList.Funds.Where(fund => archive.Funds.ContainsKey(fund.Key)));
        var prices = new SharePrices(options.MaxPriceDifference);

        foreach (var line in archive.ReadLines(followed))
        {
            var position = classifier.Classify(line);
            assets.Add(line, position.Asset);
            knownAssets.Observe(position.Asset);
            prices.Observe(position);
            FindPortfolio(line.Fund)?.Positions.Add(position);
        }

        foreach (var positions in portfolios.Values.Select(portfolio => portfolio.Positions))
        {
            for (var index = 0; index < positions.Count; index++)
            {
                positions[index] = knownAssets.Identify(prices.Identify(positions[index]));
            }
        }

        foreach (var hiddenLine in archive.ReadHiddenLines())
        {
            FindPortfolio(hiddenLine.Fund)?.HiddenLines.Add(hiddenLine);
        }

        var heldAssets = portfolios.Values
            .SelectMany(portfolio => portfolio.Positions)
            .Select(position => position.Asset.Key.Underlying)
            .ToHashSet();
        return new CdaMonth(archive.ReferenceDate, [.. portfolios.Values], [.. assets.Select(heldAssets, knownAssets)], prices);

        // Every fund with positions has a net asset value. If one of the list does not, CVM changed its files, and the
        // fund would look as if it had not delivered.
        DeclaredPortfolio? FindPortfolio(Cnpj fund) =>
            portfolios.TryGetValue(fund, out var portfolio) ? portfolio
            : fundList.Funds.ContainsKey(fund) ? throw new InvalidDataException($"The zip has positions of {fund}, and not its net asset value.")
            : null;
    }
}
