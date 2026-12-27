using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FundPortfolio.Ingestion.Shared;

/// <summary>
/// Identifies the same asset across funds, months and tables with a readable text, such as
/// <c>EQUITY|PETR4</c> or <c>BOND|210100|2028-09-01</c>.
/// </summary>
internal readonly record struct AssetKey(string Value)
{
    public const int MaxLength = 120;

    private const char Separator = '|';
    private const string ShortPrefix = "SHORT|";
    private const string FundPrefix = "FUND|";
    private const string FuturePrefix = "FUTURE|";
    private const string DateFormat = "yyyy-MM-dd";
    private const int HashLength = 32;

    public static readonly AssetKey Repo = new("REPO");
    public static readonly AssetKey Cash = new("CASH");
    public static readonly AssetKey Receivable = new("RECEIVABLE");
    public static readonly AssetKey Payable = new("PAYABLE");
    public static readonly AssetKey OtherLiability = new("OTHER_LIABILITY");

    /// <summary>The four above in a single line. No fund declares it: it is what the screen shows.</summary>
    public static readonly AssetKey NetCash = new("NET_CASH");

    public bool IsShort => Value.StartsWith(ShortPrefix, StringComparison.Ordinal);

    /// <summary>The asset behind a short position, or the asset itself.</summary>
    public AssetKey Underlying => IsShort ? new AssetKey(Value[ShortPrefix.Length..]) : this;

    public bool IsFuture => Underlying.Value.StartsWith(FuturePrefix, StringComparison.Ordinal);

    /// <summary>The fund behind a quota, or null when the asset is not a fund identified by CNPJ.</summary>
    public Cnpj? HeldFund =>
        Value.StartsWith(FundPrefix, StringComparison.Ordinal) ? Cnpj.ParseOrNull(Value[FundPrefix.Length..]) : null;

    /// <summary>The maturity, in the keys that end with it: bonds, options and what is traded abroad with a date.</summary>
    public DateOnly? MaturityDate =>
        DateOnly.TryParseExact(Value[(Value.LastIndexOf(Separator) + 1)..], DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    public static AssetKey Equity(string ticker) => Create("EQUITY", ticker);

    public static AssetKey Bond(string selicCode, DateOnly? maturityDate) => Create("BOND", selicCode, Text(maturityDate));

    public static AssetKey Debenture(string code) => Create("DEBENTURE", code);

    public static AssetKey Fund(Cnpj cnpj) => Create("FUND", cnpj.Value);

    public static AssetKey Foreign(string ticker) => Create("FOREIGN", ticker);

    /// <summary>Builds a key from whatever identifies the asset; a long text becomes a hash.</summary>
    public static AssetKey Create(string prefix, params ReadOnlySpan<string?> parts)
    {
        var builder = new StringBuilder(prefix);
        foreach (var part in parts)
        {
            var text = Normalize(part);
            if (text.Length > 0)
            {
                builder.Append(Separator).Append(text);
            }
        }

        // The database also has to hold the key of the short position, which is longer.
        var value = builder.ToString();
        return new AssetKey(value.Length <= MaxLength - ShortPrefix.Length ? value : prefix + Separator + Hash(value));
    }

    /// <summary>The key of a short position: the same asset, but on the other side of the portfolio.</summary>
    public AssetKey ToShort() => new(ShortPrefix + Value);

    public override string ToString() => Value;

    public static string Text(DateOnly? date) => date?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Upper case, no accents, single spaces: funds write the same text in different ways.</summary>
    private static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var character in text.WithoutAccents())
        {
            if (char.IsWhiteSpace(character))
            {
                if (builder.Length > 0 && builder[^1] != ' ')
                {
                    builder.Append(' ');
                }
            }
            else
            {
                builder.Append(character == Separator || !char.IsAscii(character) ? '?' : char.ToUpperInvariant(character));
            }
        }

        return builder.ToString().TrimEnd();
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..HashLength];
}
