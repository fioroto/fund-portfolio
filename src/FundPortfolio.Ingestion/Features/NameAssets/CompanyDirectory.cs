using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>A company as the screen shows it.</summary>
internal sealed record Company(string Name, string? Sector);

/// <summary>Finds the company behind an asset. A company has one name, in its shares, debentures and deposits.</summary>
internal sealed class CompanyDirectory
{
    private const int IssuerCodeLength = 4;

    /// <summary>A text shorter than this may be the start of many names.</summary>
    private const int ShortestCutName = 10;

    private readonly Dictionary<string, Cnpj> _declaredCodes;
    private readonly Dictionary<string, Cnpj> _matchedCodes;
    private readonly Dictionary<Cnpj, Company> _companies;
    private readonly Dictionary<Cnpj, Company> _otherIssuers;
    private readonly Dictionary<string, Cnpj> _fullNames;
    private readonly Dictionary<string, Cnpj> _shortNames;

    public CompanyDirectory(IReadOnlyList<CompanyCode> codes, IReadOnlyDictionary<AssetKey, Declarations> assets, IReadOnlyList<Declaration> declarations)
    {
        _declaredCodes = codes.Where(code => code.IsDeclared).ToDictionary(code => code.IssuerCode, code => code.Cnpj, StringComparer.Ordinal);
        _matchedCodes = codes.Where(code => !code.IsDeclared).ToDictionary(code => code.IssuerCode, code => code.Cnpj, StringComparer.Ordinal);
        var shortNames = FindShortNames(assets.Values);
        _companies = codes.GroupBy(code => code.Cnpj).ToDictionary(group => group.Key, group => Describe(group.First(), shortNames.GetValueOrDefault(group.Key, [])));
        _otherIssuers = declarations
            .Where(declaration => declaration is { IssuerCnpj: not null, IssuerName: not null, AssetType: not (AssetType.Stock or AssetType.Unit) })
            .Where(declaration => !_companies.ContainsKey(declaration.IssuerCnpj!.Value))
            .GroupBy(declaration => declaration.IssuerCnpj!.Value)
            .Select(group => (Cnpj: group.Key, Name: IssuerName.Choose(new Declarations(group))))
            .Where(issuer => issuer.Name is not null)
            .ToDictionary(issuer => issuer.Cnpj, issuer => new Company(issuer.Name!, Sector: null));
        _fullNames = IndexFullNames(codes);
        _shortNames = IndexShortNames(declarations);
    }

    /// <summary>
    /// The company that declared the code. When nobody did, the letters in the middle of the ISIN tell: they stay
    /// the same when a company changes the code of its shares.
    /// </summary>
    public Company? FindByCode(string assetCode, string? isin) => FindCnpj(assetCode, isin) is { } cnpj ? _companies[cnpj] : null;

    /// <summary>A company with shares or debentures.</summary>
    public Company? FindByCnpj(Cnpj? cnpj) => cnpj is null ? null : _companies.GetValueOrDefault(cnpj.Value);

    /// <summary>
    /// The company with shares or debentures that a text names: by its short name on the exchange ("AXIA ENERGIA ON NM"),
    /// or by its legal or trade name, even when the text stops before the end ("HAPVIDA PARTICIPACOES E INVESTIMENT").
    /// </summary>
    public Company? FindByName(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var key = CompanyName.ToKey(text);
        if (_shortNames.TryGetValue(CompanyName.ToKey(CompanyName.FromShareName(text) ?? text), out var cnpj) || _fullNames.TryGetValue(key, out cnpj))
        {
            return _companies[cnpj];
        }

        return key.Length >= ShortestCutName
            && _fullNames.Where(name => name.Key.StartsWith(key, StringComparison.Ordinal)).Select(name => name.Value).Distinct().Take(2).ToArray() is [var only]
                ? _companies[only]
                : null;
    }

    /// <summary>Whoever issued a deposit or a credit: also the banks and firms that are not public companies.</summary>
    public Company? FindIssuer(Declarations said)
    {
        var cnpj = said.MostCommon(declaration => declaration.IssuerCnpj);
        return FindByCnpj(cnpj)
            ?? (cnpj is null ? null : _otherIssuers.GetValueOrDefault(cnpj.Value))
            ?? FindByName(said.MostCommon(declaration => declaration.IssuerName))
            ?? (IssuerName.Choose(said) is { } name ? new Company(name, Sector: null) : null);
    }

    /// <summary>What the exchange calls the share, without the class and the tier of the market.</summary>
    public static IReadOnlyList<string> FindShortNames(Declarations said) => said.LatestWithRivals(declaration =>
        declaration is { Isin: not null, DeclaredName: not null } ? CompanyName.FromShareName(declaration.DeclaredName) : null);

    private static Company Describe(CompanyCode code, IReadOnlyList<string> shortNames) =>
        new(CompanyName.Choose(code.TradeName, code.LegalName, shortNames) ?? code.IssuerCode, code.Sector);

    /// <summary>The short names of each company, taken from its share that more funds hold today.</summary>
    private Dictionary<Cnpj, IReadOnlyList<string>> FindShortNames(IEnumerable<Declarations> assets) => assets
        .Where(said => said.Type is AssetType.Stock or AssetType.Unit)
        .Select(said => (Said: said, Code: said.MostCommon(declaration => declaration.AssetCode), Isin: said.MostCommon(declaration => declaration.Isin)))
        .Where(share => share.Code is not null)
        .Select(share => (Cnpj: FindCnpj(share.Code!, share.Isin), ShortNames: FindShortNames(share.Said), share.Said.LastReferenceDate, share.Said.FundCount))
        .Where(share => share is { Cnpj: not null, ShortNames.Count: > 0 })
        .GroupBy(share => share.Cnpj!.Value)
        .ToDictionary(
            group => group.Key,
            group => group.OrderByDescending(share => share.LastReferenceDate).ThenByDescending(share => share.FundCount).First().ShortNames);

    /// <summary>The legal and trade names. Two companies of the same group may share a trade name, which then tells nothing.</summary>
    private static Dictionary<string, Cnpj> IndexFullNames(IReadOnlyList<CompanyCode> codes) => codes
        .SelectMany(code => new[] { code.LegalName, code.TradeName }.OfType<string>(), (code, name) => (Key: CompanyName.ToKey(name), code.Cnpj))
        .Where(name => name.Key.Length > 0)
        .GroupBy(name => name.Key, StringComparer.Ordinal)
        .Where(group => group.Select(name => name.Cnpj).Distinct().Count() == 1)
        .ToDictionary(group => group.Key, group => group.First().Cnpj, StringComparer.Ordinal);

    /// <summary>All the short names that the shares of each company had in the period.</summary>
    private Dictionary<string, Cnpj> IndexShortNames(IReadOnlyList<Declaration> declarations) => declarations
        .Where(declaration => declaration is { AssetType: AssetType.Stock or AssetType.Unit, AssetCode: not null, Isin: not null, DeclaredName: not null })
        .Select(declaration => (Name: CompanyName.FromShareName(declaration.DeclaredName!), Cnpj: FindCnpj(declaration.AssetCode!, declaration.Isin), declaration.FundCount))
        .Where(share => share is { Name: not null, Cnpj: not null })
        .GroupBy(share => CompanyName.ToKey(share.Name!), StringComparer.Ordinal)
        .ToDictionary(
            group => group.Key,
            group => group.GroupBy(share => share.Cnpj!.Value).MaxBy(company => company.Sum(share => share.FundCount))!.Key,
            StringComparer.Ordinal);

    private Cnpj? FindCnpj(string assetCode, string? isin)
    {
        var issuerCode = assetCode[..Math.Min(IssuerCodeLength, assetCode.Length)];
        if (_declaredCodes.TryGetValue(issuerCode, out var cnpj)
            || (isin?.Length > IssuerCodeLength + 2 && _declaredCodes.TryGetValue(isin[2..(IssuerCodeLength + 2)], out cnpj))
            || _matchedCodes.TryGetValue(issuerCode, out cnpj))
        {
            return cnpj;
        }

        return null;
    }
}
