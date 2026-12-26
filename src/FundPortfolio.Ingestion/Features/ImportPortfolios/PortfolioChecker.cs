using System.Globalization;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>Turns positions into weights and checks that they explain the net asset value.</summary>
internal static class PortfolioChecker
{
    private const int WeightDecimals = 6;
    private const int MinPortfoliosToJudgeTheFile = 20;

    /// <summary>Ways of treating futures and swaps, from the simplest: when two close equally well, the first wins.</summary>
    private static readonly SumRule[] SumRules =
        [new(false, false), new(IncludesFutures: true, false), new(false, IncludesSwaps: true), new(IncludesFutures: true, IncludesSwaps: true)];

    /// <param name="month">What the file has.</param>
    /// <param name="lastNetAssetValues">The net asset value of each fund in its last portfolio before this month.</param>
    /// <param name="options">The limits.</param>
    /// <exception cref="InvalidDataException">
    /// Most portfolios fail. One in twenty always does, but when most of them do, it is the file that changed.
    /// </exception>
    public static IReadOnlyList<CheckedPortfolio> CheckAll(
        CdaMonth month, IReadOnlyDictionary<Cnpj, decimal> lastNetAssetValues, ImportPortfoliosOptions options)
    {
        var portfolios = month.Portfolios
            .Select(portfolio => Check(portfolio, month.SharePrices, lastNetAssetValues.GetValueOrDefault(portfolio.Fund.Cnpj), options))
            .ToList();
        var rejected = portfolios.Count(portfolio => portfolio.RejectionReason is not null);
        return portfolios.Count >= MinPortfoliosToJudgeTheFile && rejected > portfolios.Count / 2
            ? throw new InvalidDataException($"{rejected} of the {portfolios.Count} portfolios fail the checks.")
            : portfolios;
    }

    public static CheckedPortfolio Check(
        DeclaredPortfolio declared, SharePrices prices, decimal lastNetAssetValue, ImportPortfoliosOptions options)
    {
        var netAssetValue = declared.Fund.NetAssetValue;
        if (netAssetValue <= 0)
        {
            return Reject("The net asset value is not positive.", 0, 0, 0);
        }

        var rule = ChooseSumRule(declared);
        var hiddenLines = declared.HiddenLines.Where(line => rule.Includes(line.Application));
        var hidden = Percentage(hiddenLines.Sum(line => line.Application.Signed(line.MarketValue)));
        var grossHidden = Percentage(declared.HiddenLines.Sum(line => Math.Abs(line.MarketValue)));
        var difference = Total(declared, rule) / netAssetValue - 1;
        if (FindDefect(declared, prices, lastNetAssetValue, difference, options) is { } defect)
        {
            return Reject(defect, hidden, grossHidden, Percentage(-difference * netAssetValue));
        }

        var holdings = declared.Positions
            .GroupBy(position => (position.Asset.Key, IsIncluded: rule.Includes(position.Application)))
            .Select(group => ToHolding(group.Key.Key, group.Key.IsIncluded, [.. group]))
            .Where(holding => holding.MarketValue != 0)
            .OrderBy(holding => holding.Kind)
            .ThenByDescending(holding => Math.Abs(holding.MarketValue))
            .ThenBy(holding => holding.AssetKey.Value, StringComparer.Ordinal)
            .ToList();
        var undetailed = 100 - holdings.Sum(holding => holding.Weight ?? 0) - hidden;
        return new CheckedPortfolio(
            declared.Fund, declared.ReferenceDate, hidden, grossHidden, HiddenUntil(), undetailed, RejectionReason: null, holdings);

        CheckedPortfolio Reject(string reason, decimal hiddenShare, decimal grossHiddenShare, decimal undetailedShare) =>
            new(declared.Fund, declared.ReferenceDate, hiddenShare, grossHiddenShare, HiddenUntil(), undetailedShare, reason, []);

        DateOnly? HiddenUntil() => declared.HiddenLines.Max(line => line.HiddenUntil);

        // A net asset value of a few cents makes percentages that no column can hold, always in rejected portfolios.
        decimal Percentage(decimal value) => Math.Clamp(Math.Round(value / netAssetValue * 100, WeightDecimals), -1e9m, 1e9m);

        Holding ToHolding(AssetKey assetKey, bool isIncluded, List<Position> positions)
        {
            var value = positions.Sum(position => position.Value);
            var quantityIsKnown = positions.TrueForAll(position =>
                position.Quantity is not null && prices.Confirms(position));
            return new Holding(
                assetKey,
                !isIncluded ? HoldingKind.Derivative : value < 0 ? HoldingKind.Liability : HoldingKind.Asset,
                quantityIsKnown ? positions.Sum(position => position.Quantity) : null,
                value,
                isIncluded ? Percentage(value) : null);
        }
    }

    /// <summary>Why the portfolio cannot be published, or null.</summary>
    private static string? FindDefect(
        DeclaredPortfolio declared, SharePrices prices, decimal lastNetAssetValue, decimal difference, ImportPortfoliosOptions options)
    {
        var netAssetValue = declared.Fund.NetAssetValue;
        if (netAssetValue == lastNetAssetValue)
        {
            // Fees alone change it every day: in 22,718 pairs of months, only what the manager forgot to update repeats it.
            return "The net asset value is that of the last portfolio, to the cent.";
        }

        if (Math.Abs(difference) > options.MaxUndetailed)
        {
            return string.Create(CultureInfo.InvariantCulture, $"The weights add up to {(difference + 1) * 100:F2} % of the net asset value.");
        }

        var mispriced = declared.Positions.Where(prices.Refutes).Sum(position => Math.Abs(position.Value)) / netAssetValue;
        return mispriced > options.MaxMispriced
            ? string.Create(CultureInfo.InvariantCulture, $"{mispriced * 100:F2} % of the net asset value is in shares whose price differs from the other funds.")
            : null;
    }

    /// <summary>
    /// Some managers declare the day's adjustment of a future or swap, others the value of the contract. The
    /// adjustment is part of the net asset value and the contract is not, so what closes the sum tells them apart.
    /// </summary>
    private static SumRule ChooseSumRule(DeclaredPortfolio declared) =>
        SumRules.MinBy(rule => Math.Round(Math.Abs((Total(declared, rule) / declared.Fund.NetAssetValue) - 1), 5))!;

    private static decimal Total(DeclaredPortfolio declared, SumRule rule) =>
        declared.Positions.Where(position => rule.Includes(position.Application)).Sum(position => position.Value)
        + declared.HiddenLines.Where(line => rule.Includes(line.Application)).Sum(line => line.Application.Signed(line.MarketValue));

    private sealed record SumRule(bool IncludesFutures, bool IncludesSwaps)
    {
        public bool Includes(Application application) =>
            (IncludesFutures || !application.IsFuture()) && (IncludesSwaps || !application.IsSwap());
    }
}
