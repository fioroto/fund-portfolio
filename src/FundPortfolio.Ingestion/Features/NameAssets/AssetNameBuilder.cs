using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Builds the name, the description, the issuer and the sector of every asset that some portfolio holds.</summary>
internal sealed class AssetNameBuilder
{
    private readonly Dictionary<AssetKey, Declarations> _assets;
    private readonly Dictionary<AssetKey, AssetKey> _tickers;
    private readonly CompanyDirectory _companies;
    private readonly FundDirectory _funds;
    private readonly ShareNamer _shares;
    private readonly CreditNamer _credit;
    private readonly DerivativeNamer _derivatives;

    private AssetNameBuilder(NamingInput input)
    {
        _assets = input.Declarations.GroupBy(declaration => declaration.AssetKey).ToDictionary(group => group.Key, group => new Declarations(group));
        _tickers = FindTickers(input.NumberedAssets);
        _companies = new CompanyDirectory(input.Companies, _assets, input.Declarations);
        _funds = new FundDirectory(input.Funds, _assets, input.Declarations);
        _shares = new ShareNamer(_companies, _funds);
        _credit = new CreditNamer(_companies);
        _derivatives = new DerivativeNamer(_companies, _funds);
    }

    public static IReadOnlyList<NamedAsset> Build(NamingInput input)
    {
        var builder = new AssetNameBuilder(input);
        return [.. input.HeldAssets.Where(asset => builder.IsDeclared(asset.AssetKey) || !asset.HasName).Select(asset => builder.Name(asset.AssetKey))];
    }

    /// <summary>
    /// The ticker behind each number. The name that comes with the number is often cut and sometimes belongs to another
    /// asset: a gold ETF would show "VanEck Agribusiness". If the funds disagree about the ticker, the name stays.
    /// </summary>
    private static Dictionary<AssetKey, AssetKey> FindTickers(IEnumerable<NumberedAsset> numberedAssets) => numberedAssets
        .GroupBy(asset => asset.AssetKey, asset => asset.TickerKey)
        .Where(group => group.Distinct().Count() == 1)
        .ToDictionary(group => group.Key, group => group.First());

    /// <summary>
    /// When CVM remakes a month, an asset of an old version of a portfolio may have no declaration left. The name it
    /// already has is better than the one that could be made of nothing.
    /// </summary>
    private bool IsDeclared(AssetKey key) => _assets.ContainsKey(key.Underlying);

    /// <summary>A short position has the name of the asset, and says that it is short.</summary>
    private NamedAsset Name(AssetKey key)
    {
        var asset = NameUnderlying(key.Underlying);
        return key.IsShort
            ? asset with { AssetKey = key, AssetDescription = Wording.Join(asset.AssetDescription, "posição vendida") }
            : asset;
    }

    private NamedAsset NameUnderlying(AssetKey key)
    {
        if (NameFixed(key) is { } asset)
        {
            return asset;
        }

        var said = _assets.GetValueOrDefault(key) ?? Declarations.None;
        if (key.HeldFund is { } cnpj && _funds.FindByCnpj(cnpj) is { } fund)
        {
            return ShareNamer.NameQuota(key, fund, fund.Ticker);
        }

        return said.Type switch
        {
            AssetType.Stock or AssetType.Unit or AssetType.Bdr or AssetType.SubscriptionRight or AssetType.Etf => _shares.Name(key, said),
            AssetType.Fund => NameFundWithoutCnpj(key, said),
            AssetType.GovernmentBond => BondNamer.Name(key, said),
            AssetType.Foreign when _tickers.TryGetValue(key, out var ticker) => NameUnderlying(ticker) with { AssetKey = key },
            AssetType.Foreign => ForeignNamer.Name(key, said),
            AssetType.Debenture => _credit.NameDebenture(key, said),
            AssetType.BankDeposit or AssetType.PrivateCredit => _credit.NameDepositOrCredit(key, said),
            AssetType.Option => _derivatives.NameOption(key, said),
            AssetType.Future => _derivatives.NameFuture(key, said),
            AssetType.Forward => _derivatives.NameForward(key, said),
            AssetType.Swap => DerivativeNamer.NameSwap(key, said),
            _ => NameOther(key, said),
        };
    }

    /// <summary>What has a single line on the screen, whatever the fund.</summary>
    private static NamedAsset? NameFixed(AssetKey key) => key switch
    {
        _ when key == AssetKey.Repo => new NamedAsset(key, AssetType.Repo, "Operação compromissada", "Lastro em título público"),
        _ when key == AssetKey.Cash => new NamedAsset(key, AssetType.Cash, "Caixa", "Dinheiro em conta"),
        _ when key == AssetKey.NetCash =>
            new NamedAsset(key, AssetType.Cash, "Caixa e valores a liquidar", "Dinheiro em conta, valores a receber e a pagar"),
        _ when key == AssetKey.Receivable => new NamedAsset(key, AssetType.Receivable, "Valores a receber"),
        _ when key == AssetKey.Payable => new NamedAsset(key, AssetType.Payable, "Valores a pagar"),
        _ when key == AssetKey.OtherLiability => new NamedAsset(key, AssetType.Payable, "Outras obrigações"),
        _ => null,
    };

    private NamedAsset NameFundWithoutCnpj(AssetKey key, Declarations said)
    {
        if (said.MostCommon(declaration => declaration.AssetCode) is not null)
        {
            return _shares.Name(key, said);
        }

        var name = said.Latest(declaration => declaration.DeclaredName);
        return new NamedAsset(key, AssetType.Fund, name is null ? "Fundo não identificado" : FundName.WithoutLegalPart(name), "Cota de fundo")
        {
            IsIdentified = name is not null,
        };
    }

    /// <summary>What managers file under "others". A single word, such as "DEBENTURE", needs the issuer to mean something.</summary>
    private NamedAsset NameOther(AssetKey key, Declarations said)
    {
        var text = said.MostCommon(declaration => declaration.DeclaredName) is { } declared ? FreeText.ToName(declared) : null;
        var issuer = _companies.FindIssuer(said)?.Name;
        var name = text switch
        {
            null => issuer ?? "Não identificado",
            _ when issuer is not null && issuer != text && text.All(char.IsLetter) => $"{text} {issuer}",
            _ => text,
        };
        return new NamedAsset(key, AssetType.Other, name, issuer is null || name.Contains(issuer, StringComparison.Ordinal) ? "Outros ativos" : issuer)
        {
            Issuer = issuer,
            IsIdentified = (text ?? issuer) is not null,
        };
    }
}
