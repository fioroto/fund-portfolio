using System.Text.RegularExpressions;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>A fund as the screen shows it. The kind is "ETF", "FII", "FIDC" and so on.</summary>
internal sealed record Fund(Cnpj Cnpj, AssetType Type, string Name, string Kind, string? Ticker);

/// <summary>Finds the fund behind a quota, by CNPJ or by the code on the exchange.</summary>
internal sealed partial class FundDirectory
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase;
    private const int TimeoutInMilliseconds = 1000;
    private const int IssuerCodeLength = 4;
    private const string QuotaSuffix = "11";

    private readonly Dictionary<Cnpj, Fund> _funds;
    private readonly Dictionary<string, Fund> _fundsByIssuerCode;

    public FundDirectory(IReadOnlyList<KnownFund> knownFunds, IReadOnlyDictionary<AssetKey, Declarations> assets, IReadOnlyList<Declaration> declarations)
    {
        var known = knownFunds.ToDictionary(fund => fund.Cnpj);
        var declared = assets.Where(pair => pair.Key.HeldFund is not null).ToDictionary(pair => pair.Key.HeldFund!.Value, pair => pair.Value);
        var tickers = FindTickers(knownFunds, declarations);
        _funds = known.Keys.Union(declared.Keys).ToDictionary(
            cnpj => cnpj,
            cnpj => Describe(cnpj, known.GetValueOrDefault(cnpj), declared.GetValueOrDefault(cnpj) ?? Declarations.None, tickers.GetValueOrDefault(cnpj)));
        _fundsByIssuerCode = tickers.ToDictionary(pair => pair.Value[..IssuerCodeLength], pair => _funds[pair.Key], StringComparer.Ordinal);
    }

    public Fund? FindByCnpj(Cnpj cnpj) => _funds.GetValueOrDefault(cnpj);

    /// <summary>The fund that trades as BOVA11, or whose new quotas trade as HGLG13.</summary>
    public Fund? FindByTicker(string ticker) => _fundsByIssuerCode.GetValueOrDefault(ticker[..Math.Min(IssuerCodeLength, ticker.Length)]);

    /// <summary>
    /// The ticker in the list, or else the one that the funds write next to the CNPJ. A manager may write it next
    /// to the wrong fund, so each ticker stays with the fund that has more votes.
    /// </summary>
    private static Dictionary<Cnpj, string> FindTickers(IReadOnlyList<KnownFund> knownFunds, IReadOnlyList<Declaration> declarations)
    {
        var listed = knownFunds.Where(fund => fund.Ticker?.Length > IssuerCodeLength).Select(fund => (fund.Cnpj, Ticker: fund.Ticker!, Votes: int.MaxValue));
        var written =
            from declaration in declarations
            where declaration.AssetKey.HeldFund is not null
                && declaration.AssetCode?.Length == IssuerCodeLength + QuotaSuffix.Length
                && declaration.AssetCode.EndsWith(QuotaSuffix, StringComparison.Ordinal)
            group declaration by (Cnpj: declaration.AssetKey.HeldFund!.Value, Ticker: declaration.AssetCode!) into votes
            select (votes.Key.Cnpj, votes.Key.Ticker, Votes: votes.Sum(vote => vote.FundCount));
        return listed.Concat(written)
            .OrderByDescending(item => item.Votes)
            .DistinctBy(item => item.Ticker[..IssuerCodeLength], StringComparer.Ordinal)
            .DistinctBy(item => item.Cnpj)
            .ToDictionary(item => item.Cnpj, item => item.Ticker);
    }

    private static Fund Describe(Cnpj cnpj, KnownFund? known, Declarations said, string? ticker)
    {
        var cvmName = known?.CvmName ?? said.Latest(declaration => declaration.DeclaredName);
        var isEtf = known?.IsEtf ?? said.Type == AssetType.Etf;
        return new Fund(
            cnpj,
            isEtf ? AssetType.Etf : AssetType.Fund,
            known?.ListedName ?? (cvmName is null ? cnpj.Value : FundName.WithoutLegalPart(cvmName)),
            isEtf ? "ETF" : FindKind(cvmName ?? known?.ListedName ?? string.Empty),
            ticker);
    }

    private static string FindKind(string name) => name switch
    {
        _ when Fiagro().IsMatch(name) => "Fiagro",
        _ when ReceivablesFund().IsMatch(name) => "FIDC",
        _ when RealEstateFund().IsMatch(name) => "FII",
        _ when PrivateEquityFund().IsMatch(name) => "FIP",
        _ => "fundo",
    };

    [GeneratedRegex(@"\bFIAGRO\b|CADEIAS PRODUTIVAS|CADEIAS DO AGRO", Options, TimeoutInMilliseconds)]
    private static partial Regex Fiagro();

    [GeneratedRegex(@"\b(FIC-?)?FIDCS?\b|DIREITOS CREDIT", Options, TimeoutInMilliseconds)]
    private static partial Regex ReceivablesFund();

    [GeneratedRegex(@"\bFIIS?\b|\bIMOB", Options, TimeoutInMilliseconds)]
    private static partial Regex RealEstateFund();

    [GeneratedRegex(@"\bFIPS?\b|PARTICIPA[CÇ][OÕ]ES", Options, TimeoutInMilliseconds)]
    private static partial Regex PrivateEquityFund();
}
