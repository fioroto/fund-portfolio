using System.Globalization;
using System.Text;

namespace FundPortfolio.Ingestion.Shared;

internal static class PlainText
{
    /// <summary>The same text without accents: some managers write them and others do not.</summary>
    public static string WithoutAccents(this string text) =>
        string.Concat(text.Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark));
}
