using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FundPortfolio.Ingestion.Shared;

/// <summary>The hash of what would be stored, to find out whether anything changed since the last time.</summary>
internal sealed class ContentHash
{
    private readonly StringBuilder _text = new();

    public ContentHash AddLine(params ReadOnlySpan<object?> values)
    {
        foreach (var value in values)
        {
            // 10.0 and 10.00 are the same number.
            _text.Append(value is decimal number ? number.ToString("0.########", CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture)).Append(';');
        }

        _text.Append('\n');
        return this;
    }

    public override string ToString() => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(_text.ToString())));
}
