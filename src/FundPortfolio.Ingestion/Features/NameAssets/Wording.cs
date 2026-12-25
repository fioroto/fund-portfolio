using System.Globalization;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Puts together the line below the name.</summary>
internal static class Wording
{
    /// <summary>Joins what is known with commas, and starts with a capital letter.</summary>
    public static string? Join(params ReadOnlySpan<string?> parts)
    {
        var text = string.Join(", ", parts.ToArray().Where(part => !string.IsNullOrEmpty(part)));
        return text.Length == 0 ? null : Capitalize(text);
    }

    public static string Capitalize(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    public static string? Maturity(DateOnly? date) =>
        date is null ? null : string.Create(CultureInfo.InvariantCulture, $"vence em {date:dd/MM/yyyy}");
}
