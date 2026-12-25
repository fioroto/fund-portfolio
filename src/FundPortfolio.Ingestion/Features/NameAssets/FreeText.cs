using System.Globalization;
using System.Text.RegularExpressions;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Reads what managers type when an asset has no code.</summary>
internal static partial class FreeText
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase;
    private const int TimeoutInMilliseconds = 1000;

    /// <summary>"9PSA C - PARSAN S.A - 9PSA C" is "Parsan", and "AÇÕES - BRAVEO S.A." is "Braveo".</summary>
    public static string ToName(string text)
    {
        var name = CompanyName.WithoutLegalForm(ShareLabel().Replace(CodeAround().Replace(text.Trim(), "${name}"), string.Empty));
        return TitleCase.Apply(name.Length > 0 ? name : text);
    }

    /// <summary>"DEBENTURES / ISIN: BRLIGTDBS0L2 / 15/12/2037" matures on 15/12/2037.</summary>
    public static DateOnly? FindDate(string? text) =>
        text is not null && Date().Match(text) is { Success: true } match
        && DateOnly.TryParseExact(match.Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    [GeneratedRegex(@"^(?<code>.+?) - (?<name>.+) - \k<code>$", Options, TimeoutInMilliseconds)]
    private static partial Regex CodeAround();

    /// <summary>The word "AÇÕES" before or after the name. In some files, the letters with accents became blanks or question marks.</summary>
    [GeneratedRegex(@"^(A([CÇ][OÕ]|\?\?| )ES|A[CÇ][AÃ]O( [OP]N)?) - | A([CÇ][OÕ]|\?\?| )ES$", Options, TimeoutInMilliseconds)]
    private static partial Regex ShareLabel();

    [GeneratedRegex(@"\b\d{2}/\d{2}/\d{4}\b", Options, TimeoutInMilliseconds)]
    private static partial Regex Date();
}
