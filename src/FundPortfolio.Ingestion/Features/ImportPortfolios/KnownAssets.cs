using System.Text.RegularExpressions;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>
/// The shares, quotas and debentures that the funds declared in the month. Managers disagree about some of them: they
/// file a share as "other", with the code in the text, as in "BPAC11 - BANCO BTG PACTUAL SA - BPAC11", or write the
/// CNPJ of the exchange next to the code of a fund. Each code is what most lines say it is, unless the list of funds
/// has it.
/// </summary>
/// <param name="listedFunds">The funds of the list that delivered in the month, with their codes.</param>
internal sealed partial class KnownAssets(IEnumerable<KeyValuePair<Cnpj, string?>> listedFunds)
{
    private const int IssuerCodeLength = 4;

    private readonly Dictionary<string, IdentifiedAsset> _listedFunds = listedFunds
        .Where(fund => fund.Value is not null)
        .DistinctBy(fund => fund.Value, StringComparer.Ordinal)
        .ToDictionary(fund => fund.Value!, fund => new IdentifiedAsset(AssetKey.Fund(fund.Key), AssetType.Fund, fund.Value), StringComparer.Ordinal);

    private readonly Dictionary<string, Dictionary<AssetKey, (IdentifiedAsset Asset, int Lines)>> _assets = new(StringComparer.Ordinal);
    private readonly Dictionary<AssetKey, Dictionary<string, int>> _issuerCodes = [];

    public void Observe(IdentifiedAsset asset)
    {
        var isListed = asset.Type is AssetType.Stock or AssetType.Unit or AssetType.Bdr or AssetType.Etf or AssetType.Fund or AssetType.Debenture;
        if (asset.Code is null || !isListed)
        {
            return;
        }

        if (!_assets.TryGetValue(asset.Code, out var candidates))
        {
            _assets[asset.Code] = candidates = [];
        }

        var key = asset.Key.Underlying;
        candidates[key] = candidates.TryGetValue(key, out var known) ? known with { Lines = known.Lines + 1 } : (asset with { Key = key }, 1);
        if (!_issuerCodes.TryGetValue(key, out var issuerCodes))
        {
            _issuerCodes[key] = issuerCodes = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        var issuerCode = IssuerCode(asset.Code);
        issuerCodes[issuerCode] = issuerCodes.GetValueOrDefault(issuerCode) + 1;
    }

    /// <summary>The position with the asset that its code stands for, or the same position when there is nothing to correct.</summary>
    public Position Identify(Position position) => position.Application is Application.Other or Application.OtherLiability
        ? IdentifyByText(position)
        : position with { Asset = Identify(position.Asset) };

    /// <summary>The quota of a fund appears with its CNPJ, without any, and with the CNPJ of another company.</summary>
    public IdentifiedAsset Identify(IdentifiedAsset declared)
    {
        var mayBeQuota = declared.Type is AssetType.Stock or AssetType.Unit or AssetType.SubscriptionRight or AssetType.Etf or AssetType.Fund;
        return mayBeQuota && Find(declared.Code) is { Type: not AssetType.Debenture } asset && asset.Key != declared.Key.Underlying
            ? declared with { Key = declared.Key.IsShort ? asset.Key.ToShort() : asset.Key }
            : declared;
    }

    private Position IdentifyByText(Position position)
    {
        if (position.Asset is not { Code: null, Name: { } text }
            || Code().Match(text) is not { Success: true } match
            || Find(match.Groups["code"].Value.ToUpperInvariant()) is not { } asset)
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

    private IdentifiedAsset? Find(string? code)
    {
        if (code is null)
        {
            return null;
        }

        if (_listedFunds.TryGetValue(code, out var fund))
        {
            return fund;
        }

        if (!_assets.TryGetValue(code, out var candidates))
        {
            return null;
        }

        return candidates.Values
            .Where(candidate => IsOwner(candidate.Asset.Key, code))
            .OrderByDescending(candidate => candidate.Lines)
            .ThenBy(candidate => candidate.Asset.Key.HeldFund is null)
            .ThenBy(candidate => candidate.Asset.Key.Value, StringComparer.Ordinal)
            .Select(candidate => candidate.Asset)
            .FirstOrDefault() ?? new IdentifiedAsset(AssetKey.Equity(code), AssetType.Fund, code);
    }

    /// <summary>
    /// All the codes of a fund start with the same four letters. A CNPJ that comes with the letters of several funds
    /// is the one of the exchange, unless most of its lines agree on the letters.
    /// </summary>
    private bool IsOwner(AssetKey key, string code)
    {
        var lines = _issuerCodes[key];
        return lines[IssuerCode(code)] * 2 > lines.Values.Sum();
    }

    /// <summary>The letters that a code shares with the others of its issuer. Managers may type less than that in its place.</summary>
    private static string IssuerCode(string code) => code[..Math.Min(IssuerCodeLength, code.Length)];

    /// <summary>The whole text is the code, or it is what comes after the last hyphen.</summary>
    [GeneratedRegex(
        @"^(.* - )?(?<code>[A-Z][A-Z0-9]{3}([A-Z0-9]?\d))$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex Code();
}
