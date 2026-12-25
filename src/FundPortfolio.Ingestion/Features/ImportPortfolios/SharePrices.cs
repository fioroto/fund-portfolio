using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>
/// The price of each share in the month, as most funds declare it. On the same day the same share has a single
/// price, so a line with another price has a wrong quantity or a wrong value.
/// </summary>
internal sealed class SharePrices
{
    private const int MinObservations = 3;

    private readonly Dictionary<AssetKey, List<double>> _observations = [];
    private readonly Dictionary<AssetKey, double?> _medians = [];

    public void Observe(Position position)
    {
        if (Price(position) is not { } price)
        {
            return;
        }

        var asset = position.Asset.Key.Underlying;
        if (!_observations.TryGetValue(asset, out var prices))
        {
            _observations[asset] = prices = [];
        }

        prices.Add(price);
    }

    /// <summary>Whether the quantity of the position agrees with its value. Without a price to compare, it does.</summary>
    public bool Confirms(Position position, decimal maxDifference) =>
        Price(position) is not { } price
        || Median(position.Asset.Key.Underlying) is not { } median
        || Math.Abs((price / median) - 1) <= (double)maxDifference;

    private static double? Price(Position position) =>
        position is { Application: Application.Share or Application.BorrowedShare, Asset.Code: not null, Quantity: { } quantity, Value: not 0 }
            ? Math.Abs((double)position.Value / (double)quantity)
            : null;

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
