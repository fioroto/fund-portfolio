using System.Diagnostics.CodeAnalysis;

namespace FundPortfolio.Ingestion.Shared;

/// <summary>
/// The number that identifies a Brazilian company or fund, kept as text without punctuation.
/// It is never a number: since July 2026 the first twelve positions may hold letters.
/// </summary>
internal readonly record struct Cnpj
{
    public const int Length = 14;

    private const int CheckDigits = 2;

    private readonly string? _value;

    private Cnpj(string value) => _value = value;

    public string Value => _value ?? throw new InvalidOperationException("The CNPJ was not set.");

    public static Cnpj Parse(string text) =>
        TryParse(text, out var cnpj) ? cnpj : throw new FormatException($"'{text}' is not a CNPJ.");

    public static Cnpj? ParseOrNull(string? text) => TryParse(text, out var cnpj) ? cnpj : null;

    public static bool TryParse([NotNullWhen(true)] string? text, out Cnpj cnpj)
    {
        cnpj = default;
        if (text is null)
        {
            return false;
        }

        Span<char> value = stackalloc char[Length];
        var length = 0;
        foreach (var character in text)
        {
            if (character is '.' or '/' or '-' or ' ')
            {
                continue;
            }

            var allowed = char.IsAsciiDigit(character)
                || (char.IsAsciiLetter(character) && length < Length - CheckDigits);
            if (!allowed || length == Length)
            {
                return false;
            }

            value[length++] = char.ToUpperInvariant(character);
        }

        if (length != Length)
        {
            return false;
        }

        cnpj = new Cnpj(value.ToString());
        return true;
    }

    public override string ToString() => _value ?? string.Empty;
}
