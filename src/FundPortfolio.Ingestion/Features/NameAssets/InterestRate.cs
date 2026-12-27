using System.Globalization;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Writes the rate of a deposit or of a credit: "DI + 1,40% a.a.".</summary>
internal static class InterestRate
{
    private const decimal WholeIndex = 100;

    /// <summary>Some managers file prices in the columns of rates. A wrong rate on the screen is worse than none.</summary>
    private const decimal HighestCredibleRate = 30;
    private const decimal LowestCrediblePercentage = 50;
    private const decimal HighestCrediblePercentage = 200;

    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>The indexes of CVM, with the article that goes with each one.</summary>
    private static readonly Dictionary<string, (string Name, string Of)> Indexes = new(StringComparer.Ordinal)
    {
        ["DI1"] = ("DI", "do"),
        ["SEL"] = ("Selic", "da"),
        ["IAP"] = ("IPCA", "do"),
        ["INP"] = ("INPC", "do"),
        ["IPC"] = ("IPC", "do"),
        ["IGM"] = ("IGP-M", "do"),
        ["DOL"] = ("Dólar", "do"),
        ["TR"] = ("TR", "da"),
    };

    public static string? Describe(string? indexCode, decimal? percentage, decimal? spread, decimal? fixedRate)
    {
        if (fixedRate is not null)
        {
            return fixedRate is > 0 and <= HighestCredibleRate ? Yearly(fixedRate.Value) : null;
        }

        if (indexCode is null || !Indexes.TryGetValue(indexCode, out var index))
        {
            return null;
        }

        // The percentage of the index comes twice from some managers.
        var share = percentage ?? WholeIndex;
        var rate = spread is null || spread == share ? 0 : Math.Round(spread.Value, 2);
        if (share is < LowestCrediblePercentage or > HighestCrediblePercentage || rate is < 0 or > HighestCredibleRate)
        {
            return null;
        }

        return (share, rate) switch
        {
            (WholeIndex, 0) => indexCode == "DI1" ? "100% do DI" : index.Name,
            (WholeIndex, _) => $"{index.Name} + {Yearly(rate)}",
            (_, 0) => $"{Percentage(share)} {index.Of} {index.Name}",
            _ => $"{Percentage(share)} {index.Of} {index.Name} + {Yearly(rate)}",
        };
    }

    private static string Yearly(decimal rate) => rate.ToString("0.00", Brazil) + "% a.a.";

    private static string Percentage(decimal share) => share.ToString("0.##", Brazil) + "%";
}
