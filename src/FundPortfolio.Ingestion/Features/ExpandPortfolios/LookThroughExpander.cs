using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

/// <summary>
/// Replaces each quota by the assets of its fund, in proportion to how much of the fund the portfolio owns. An ETF
/// stays as a quota, and so does a fund without a good portfolio in the month or that hides too much.
/// What is only money on its way in or out becomes a single line of cash.
/// </summary>
internal sealed class LookThroughExpander
{
    private const int WeightDecimals = 6;
    private const int ValueDecimals = 2;

    private readonly StoredPortfolio _portfolio;
    private readonly StoredMonth _month;
    private readonly ExpandPortfoliosOptions _options;

    private readonly Dictionary<(AssetKey Key, bool IsDerivative), (decimal Value, decimal? Quantity)> _lines = [];
    private decimal _hidden;
    private decimal _unavailable;
    private DateOnly? _hiddenUntil;

    private LookThroughExpander(StoredPortfolio portfolio, StoredMonth month, ExpandPortfoliosOptions options)
    {
        _portfolio = portfolio;
        _month = month;
        _options = options;
    }

    public static LookThroughPortfolio Expand(Cnpj fund, StoredMonth month, ExpandPortfoliosOptions options)
    {
        var expander = new LookThroughExpander(month.Portfolios[fund], month, options);
        expander.OpenAllLevels();
        return expander.ToLookThroughPortfolio();
    }

    /// <summary>
    /// The portfolio, then the funds inside it, then the funds inside those. A fund reached by several paths is
    /// opened once per level, and funds that invest in each other fade away until the last level.
    /// </summary>
    private void OpenAllLevels()
    {
        // The stake is the fraction of each fund that belongs to the portfolio.
        var stakes = new Dictionary<Cnpj, decimal> { [_portfolio.Cnpj] = 1 };
        for (var depth = 0; stakes.Count > 0; depth++)
        {
            var innerStakes = new Dictionary<Cnpj, decimal>();
            foreach (var (cnpj, stake) in stakes)
            {
                var fund = _month.Portfolios[cnpj];
                _hidden += stake * fund.NetAssetValue * fund.HiddenPercentage / 100;
                AddUnavailable(stake * fund.NetAssetValue * fund.GrossHiddenPercentage / 100, fund.HiddenUntil);
                foreach (var holding in fund.Holdings)
                {
                    var value = stake * holding.MarketValue;
                    if (depth < _options.MaxDepth && FindFund(holding.HeldFund) is { } inner && CanBeOpened(inner))
                    {
                        innerStakes[inner.Cnpj] = innerStakes.GetValueOrDefault(inner.Cnpj) + (value / inner.NetAssetValue);
                    }
                    else
                    {
                        Keep(holding, value, isDirect: depth == 0);
                    }
                }
            }

            stakes = innerStakes;
        }
    }

    private StoredPortfolio? FindFund(Cnpj? cnpj) => cnpj is null ? null : _month.Portfolios.GetValueOrDefault(cnpj.Value);

    private bool CanBeOpened(StoredPortfolio fund) => !fund.IsEtf && fund.GrossHiddenPercentage <= _options.MaxHidden * 100;

    private void Keep(StoredHolding holding, decimal value, bool isDirect)
    {
        var quantity = isDirect ? holding.Quantity : null;
        if (holding.HoldingKind == HoldingKind.Derivative)
        {
            Add(holding.AssetKey, isDerivative: true, value, quantity);
        }
        else if (holding.AssetKey.IsFuture)
        {
            // What enters the sum is the adjustment of the day, paid in cash on the next one. Its weight would pass for
            // the size of the position. A future without quantity was closed during the month.
            Add(AssetKey.NetCash, isDerivative: false, value, quantity: null);
            if (holding.Quantity is not null)
            {
                Add(holding.AssetKey, isDerivative: true, value: 0, quantity);
            }
        }
        else
        {
            Add(IsCash(holding.AssetKey) ? AssetKey.NetCash : holding.AssetKey, isDerivative: false, value, quantity);
        }

        if (FindFund(holding.HeldFund) is { IsEtf: false } hiddenFund)
        {
            AddUnavailable(value * hiddenFund.GrossHiddenPercentage / 100, hiddenFund.HiddenUntil);
        }
        else if (holding.HeldFund is { } cnpj && _month.LateFunds.Contains(cnpj))
        {
            AddUnavailable(value, hiddenUntil: null);
        }
    }

    /// <summary>
    /// A fund that sold shares and bought others has yet to receive for the first and to pay for the second. Apart, the
    /// two lines may pass 50 % of a portfolio that has 1 % in cash.
    /// </summary>
    private static bool IsCash(AssetKey asset) =>
        asset == AssetKey.Cash || asset == AssetKey.Receivable || asset == AssetKey.Payable || asset == AssetKey.OtherLiability;

    private void Add(AssetKey asset, bool isDerivative, decimal value, decimal? quantity)
    {
        var key = (asset, isDerivative);
        _lines[key] = _lines.TryGetValue(key, out var line) ? (line.Value + value, line.Quantity + quantity) : (value, quantity);
    }

    private void AddUnavailable(decimal value, DateOnly? hiddenUntil)
    {
        _unavailable += value;
        if (_hiddenUntil is null || hiddenUntil > _hiddenUntil)
        {
            _hiddenUntil = hiddenUntil;
        }
    }

    private LookThroughPortfolio ToLookThroughPortfolio()
    {
        var holdings = _lines
            .Select(line => ToHolding(line.Key.Key, line.Key.IsDerivative, line.Value.Value, line.Value.Quantity))
            .Where(holding => holding.MarketValue != 0 || holding.Kind == HoldingKind.Derivative)
            .OrderBy(holding => holding.Kind)
            .ThenByDescending(holding => Math.Abs(holding.MarketValue))
            .ThenBy(holding => holding.AssetKey.Value, StringComparer.Ordinal)
            .ToList();
        var hidden = Percentage(_hidden);
        var undetailed = 100 - holdings.Sum(holding => holding.Weight ?? 0) - hidden;
        var reachedMaxDepth = holdings.Exists(holding => FindFund(holding.AssetKey.HeldFund) is { } fund && CanBeOpened(fund));
        return new LookThroughPortfolio(
            _portfolio.PortfolioId,
            hidden,
            _hiddenUntil,
            undetailed,
            Percentage(_unavailable),
            PresentationSelector.Select(holdings, _portfolio.IsEtf, _options),
            reachedMaxDepth,
            holdings);
    }

    private LookThroughHolding ToHolding(AssetKey assetKey, bool isDerivative, decimal value, decimal? quantity) => new(
        assetKey,
        isDerivative ? HoldingKind.Derivative : value < 0 ? HoldingKind.Liability : HoldingKind.Asset,
        quantity,
        Math.Round(value, ValueDecimals),
        isDerivative ? null : Percentage(value));

    private decimal Percentage(decimal value) => Math.Round(value / _portfolio.NetAssetValue * 100, WeightDecimals);
}
