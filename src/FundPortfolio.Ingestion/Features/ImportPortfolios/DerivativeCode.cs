using System.Globalization;
using System.Text.RegularExpressions;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>
/// Each manager writes the same contract in a different way: "DI1FUTF28", "FUT DI1/F28", "DI FUTURO BMF - 03/01/2028".
/// All of them become the code of the exchange.
/// </summary>
internal static partial class DerivativeCode
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture;
    private const int TimeoutInMilliseconds = 1000;

    /// <summary>The letter of each month, from January to December.</summary>
    private const string MonthLetters = "FGHJKMNQUVXZ";

    private static readonly Dictionary<string, string> UnderlyingsByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DI"] = "DI1",
        ["DAP"] = "DAP",
        ["CUPOM IPCA"] = "DAP",
        ["DOL"] = "DOL",
        ["WDO"] = "WDO",
        ["MINI DOLAR"] = "WDO",
        ["IND"] = "IND",
        ["MINI IBOVESP"] = "WIN",
        ["BGI"] = "BGI",
        ["CCM"] = "CCM",
    };

    /// <summary>DI1F28: what is traded, and the month of the maturity.</summary>
    public static string? FindFuture(string? text)
    {
        if (text is null)
        {
            return null;
        }

        if (FutureWithCode().Match(text) is { Success: true } coded)
        {
            return coded.Groups["underlying"].Value + coded.Groups["month"].Value;
        }

        return FutureWithDate().Match(text) is { Success: true } dated
            && UnderlyingsByName.TryGetValue(dated.Groups["name"].Value, out var underlying)
            && ParseDate(dated) is { } maturity
                ? string.Create(CultureInfo.InvariantCulture, $"{underlying}{MonthLetters[maturity.Month - 1]}{maturity:yy}")
                : null;
    }

    /// <summary>"ABEVE154 - 15/05/2026": the code is not enough, because the exchange uses it again in other years.</summary>
    public static (string Code, DateOnly MaturityDate)? FindOption(string? text) =>
        text is not null && OptionWithDate().Match(text) is { Success: true } match && ParseDate(match) is { } maturity
            ? (match.Groups["code"].Value, maturity)
            : null;

    private static DateOnly? ParseDate(Match match) =>
        DateOnly.TryParseExact(match.Groups["date"].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>"IBRX50" is an index, and not a contract that matures in November 2050. The year does not tell: DAPQ60 exists.</summary>
    [GeneratedRegex(@"(?<![A-Z0-9])(?!IBRX50)(?<underlying>[A-Z][A-Z0-9]{2,4}?)(FUT|F|/|-)?(?<month>[FGHJKMNQUVXZ]\d{2})(?![A-Z0-9])", Options, TimeoutInMilliseconds)]
    private static partial Regex FutureWithCode();

    [GeneratedRegex(@"^(?<name>.+?)( FUTURO)?( BMF| BM&F)? - (?<date>\d{2}/\d{2}/\d{4})$", Options | RegexOptions.IgnoreCase, TimeoutInMilliseconds)]
    private static partial Regex FutureWithDate();

    [GeneratedRegex(@"^(O[CV] )?(?<code>[A-Z][A-Z0-9]{3}[A-X]\d{1,4}([A-Z]+\d*)?) - (?<date>\d{2}/\d{2}/\d{4})$", Options, TimeoutInMilliseconds)]
    private static partial Regex OptionWithDate();
}
