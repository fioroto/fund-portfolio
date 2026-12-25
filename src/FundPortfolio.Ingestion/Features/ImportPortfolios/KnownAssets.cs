using System.Text.RegularExpressions;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>
/// The shares and debentures that the funds declared in the month. Some managers file them as "other", with the
/// code in the text, as in "BPAC11 - BANCO BTG PACTUAL SA - BPAC11". It is the same asset when another line files
/// the same code properly.
/// </summary>
internal sealed partial class KnownAssets
{
    private readonly Dictionary<string, IdentifiedAsset> _assets = new(StringComparer.Ordinal);

    public void Observe(IdentifiedAsset asset)
    {
        var isListed = asset.Type is AssetType.Stock or AssetType.Unit or AssetType.Bdr or AssetType.Etf or AssetType.Fund or AssetType.Debenture;
        if (asset.Code is null || !isListed)
        {
            return;
        }

        // The same ETF appears with and without the CNPJ. The CNPJ says more.
        if (!_assets.TryGetValue(asset.Code, out var known) || (known.Key.HeldFund is null && asset.Key.Underlying.HeldFund is not null))
        {
            _assets[asset.Code] = asset with { Key = asset.Key.Underlying };
        }
    }

    /// <summary>The position with the asset that its text names, or the same position when it does not name any.</summary>
    public Position Identify(Position position)
    {
        if (position is not { Application: Application.Other or Application.OtherLiability, Asset: { Code: null, Name: { } text } }
            || Code().Match(text) is not { Success: true } match
            || !_assets.TryGetValue(match.Groups["code"].Value.ToUpperInvariant(), out var asset))
        {
            return position;
        }

        if (position.Application == Application.OtherLiability)
        {
            return asset.Type == AssetType.Debenture
                ? position
                : position with { Asset = asset with { Key = asset.Key.ToShort() }, Application = Application.BorrowedShare };
        }

        return position with
        {
            Asset = asset,
            Application = asset.Type == AssetType.Debenture ? Application.Debenture : Application.Share,
        };
    }

    /// <summary>The whole text is the code, or it is what comes after the last hyphen.</summary>
    [GeneratedRegex(
        @"^(.* - )?(?<code>[A-Z][A-Z0-9]{3}([A-Z0-9]?\d))$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex Code();
}
