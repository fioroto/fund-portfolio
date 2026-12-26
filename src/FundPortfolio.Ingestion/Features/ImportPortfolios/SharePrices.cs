using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>
/// The price of each share in the month, as most funds declare it. On the same day the same share has a single
/// price, so a line with another price has a wrong quantity or a wrong value.
/// </summary>
/// <param name="maxDifference">Two prices are the same when they differ by no more than this fraction.</param>
internal sealed class SharePrices(decimal maxDifference)
{
    private const int MinObservations = 3;
    private const int ManyObservations = 10;
    private const int IssuerCodeLength = 4;

    private readonly Dictionary<AssetKey, List<double>> _observations = [];
    private readonly Dictionary<AssetKey, double?> _medians = [];
    private readonly Dictionary<string, Dictionary<AssetKey, IdentifiedAsset>> _sharesByIssuerCode = new(StringComparer.Ordinal);
    private readonly Dictionary<Cnpj, Dictionary<string, int>> _issuerCodes = [];

    public void Observe(Position position)
    {
        if (position.Asset.Code is not { Length: > IssuerCodeLength } code || Price(position) is not { } price)
        {
            return;
        }

        var asset = position.Asset with { Key = position.Asset.Key.Underlying };
        if (!_observations.TryGetValue(asset.Key, out var prices))
        {
            _observations[asset.Key] = prices = [];
        }

        prices.Add(price);
        if (asset.Key.HeldFund is not null)
        {
            return;
        }

        var issuerCode = code[..IssuerCodeLength];
        if (!_sharesByIssuerCode.TryGetValue(issuerCode, out var shares))
        {
            _sharesByIssuerCode[issuerCode] = shares = [];
        }

        shares.TryAdd(asset.Key, asset);
        if (position.Issuer is { } issuer)
        {
            if (!_issuerCodes.TryGetValue(issuer, out var issuerCodes))
            {
                _issuerCodes[issuer] = issuerCodes = new Dictionary<string, int>(StringComparer.Ordinal);
            }

            issuerCodes[issuerCode] = issuerCodes.GetValueOrDefault(issuerCode) + 1;
        }
    }

    /// <summary>
    /// Finds the share of a line that has no code, such as "BTGP BANCO UNIT" filed as a subscription receipt among the
    /// other assets: it is the only one of that company with that price. When none or several have it, the line stays as
    /// declared. The quota of a fund needs no code: the CNPJ is enough.
    /// </summary>
    public Position Identify(Position position)
    {
        if (position is not { Asset.Code: null, Issuer: { } issuer }
            || position.Asset.Key.Underlying.HeldFund is not null
            || Price(position) is not { } price
            || FindIssuerCode(issuer) is not { } issuerCode)
        {
            return position;
        }

        var matches = _sharesByIssuerCode[issuerCode].Values
            .Where(share => Median(share.Key) is { } median && AreEqual(price, median))
            .Take(2)
            .ToList();
        return matches is [var match]
            ? position with
            {
                Asset = position.Asset.Key.IsShort ? match with { Key = match.Key.ToShort() } : match,
                Application = position.Application == Application.Other ? Application.Share : position.Application,
            }
            : position;
    }

    /// <summary>Whether the quantity of the position agrees with its value. Without a price to compare, it does.</summary>
    public bool Confirms(Position position) =>
        Price(position) is not { } price || Median(position.Asset.Key.Underlying) is not { } median || AreEqual(price, median);

    /// <summary>
    /// Whether many funds agree on another price. Warrants and the receipts of foreign shares do not count: they trade so
    /// little that each manager makes its own price.
    /// </summary>
    public bool Refutes(Position position) =>
        position.Asset.Type is AssetType.Stock or AssetType.Unit
        && !Confirms(position)
        && _observations[position.Asset.Key.Underlying].Count >= ManyObservations;

    /// <summary>
    /// Most lines have the code and not the company. The first four letters of the code are the same in every share of a
    /// company, and the few lines that have both tell which letters are whose.
    /// </summary>
    private string? FindIssuerCode(Cnpj issuer) => _issuerCodes.TryGetValue(issuer, out var issuerCodes)
        ? issuerCodes.OrderByDescending(code => code.Value).ThenBy(code => code.Key, StringComparer.Ordinal).First().Key
        : null;

    private static double? Price(Position position) =>
        position is { Quantity: { } quantity, Value: not 0 } && IsShare(position) ? Math.Abs((double)position.Value / (double)quantity) : null;

    private static bool IsShare(Position position) =>
        position.Application is Application.Share or Application.BorrowedShare
        || position.Asset.Type is AssetType.Stock or AssetType.Unit or AssetType.Bdr or AssetType.SubscriptionRight;

    private bool AreEqual(double price, double median) => Math.Abs((price / median) - 1) <= (double)maxDifference;

    private double? Median(AssetKey asset)
    {
        if (!_medians.TryGetValue(asset, out var median))
        {
            _medians[asset] = median = _observations.TryGetValue(asset, out var prices) && prices.Count >= MinObservations
                ? prices.Order().ElementAt(prices.Count / 2)
                : null;
        }

        return median;
    }
}
