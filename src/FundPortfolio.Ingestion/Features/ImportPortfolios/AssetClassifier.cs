using System.Globalization;
using System.Text.RegularExpressions;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>Finds out which asset a line is about, so that the same asset gets the same key in every fund.</summary>
/// <param name="funds">Funds that delivered in the month.</param>
/// <param name="heldFunds">Funds that appear inside other funds, including those that deliver elsewhere, such as FIIs.</param>
internal sealed partial class AssetClassifier(IReadOnlyDictionary<Cnpj, CdaFund> funds, IReadOnlySet<Cnpj> heldFunds)
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture;
    private const int TimeoutInMilliseconds = 1000;
    private const string Warrant = "Bônus de subscrição";
    private const string ForeignExchanges = "US|LN|UN|UW|UP|UQ|SW|GR|IM|CN|HK";

    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    public Position Classify(CdaLine line)
    {
        var asset = Identify(line);
        return new Position(
            line.Application.IsShort() ? asset with { Key = asset.Key.ToShort() } : asset,
            line.Application,
            line.Application.Signed(line.MarketValue),
            HasQuantity(asset.Type) && line.Quantity is not 0 ? line.Quantity : null)
        {
            Issuer = line.SecurityType == Warrant ? null : line.IssuerCnpj,
        };
    }

    private IdentifiedAsset Identify(CdaLine line) => line.Application switch
    {
        Application.GovernmentBond => GovernmentBond(line),
        Application.Repo => new IdentifiedAsset(AssetKey.Repo, AssetType.Repo),
        Application.Foreign => Foreign(line),
        Application.FundQuota => FundQuota(line),
        Application.Debenture => Debenture(line),
        Application.SwapReceivable or Application.SwapPayable =>
            new IdentifiedAsset(AssetKey.Create("SWAP", line.Code, line.Description), AssetType.Swap, Name: line.Description),
        Application.BoughtOption or Application.WrittenOption => Option(line),
        Application.BoughtFuture or Application.SoldFuture => Future(line),
        Application.Forward => Derivative("FORWARD", AssetType.Forward, line),
        Application.ForwardObligation => Derivative("FORWARD_OBLIGATION", AssetType.Forward, line),
        Application.Deposit => Credit("DEPOSIT", AssetType.BankDeposit, line),
        Application.Cash => new IdentifiedAsset(AssetKey.Cash, AssetType.Cash),
        Application.Receivable => new IdentifiedAsset(AssetKey.Receivable, AssetType.Receivable),
        Application.Payable => new IdentifiedAsset(AssetKey.Payable, AssetType.Payable),
        Application.OtherLiability => new IdentifiedAsset(AssetKey.OtherLiability, AssetType.Payable, Name: line.Description),
        _ => IdentifyBySecurityType(line),
    };

    /// <summary>Lent assets, credit and "other" mix every type of asset, so the type of the security decides.</summary>
    private IdentifiedAsset IdentifyBySecurityType(CdaLine line)
    {
        if (ShareType(line.SecurityType) is { } shareType)
        {
            return Share(line, shareType);
        }

        if (line.SecurityType.StartsWith("Debênture", StringComparison.Ordinal))
        {
            return Debenture(line);
        }

        return line.Application switch
        {
            Application.Share or Application.BorrowedShare => Share(line, AssetType.Stock),
            Application.Credit => Credit("CREDIT", AssetType.PrivateCredit, line),
            _ => new IdentifiedAsset(
                AssetKey.Create("OTHER", line.Description ?? line.SecurityType, line.IssuerCnpj?.Value),
                AssetType.Other,
                Name: line.Description),
        };
    }

    private static AssetType? ShareType(string securityType) => securityType switch
    {
        _ when securityType.StartsWith("BDR", StringComparison.Ordinal) => AssetType.Bdr,
        _ when securityType.StartsWith("Ação", StringComparison.Ordinal) => AssetType.Stock,
        "Certificado de depósito de ações" or "Recibo de depósito de ações" => AssetType.Unit,
        "Recibo de subscrição" or Warrant => AssetType.SubscriptionRight,
        "Fundos de Índice" => AssetType.Etf,
        "FI Imobiliário" or "Cotas de fundos" or "Fundo de Investimento e de Cotas" => AssetType.Fund,
        _ => null,
    };

    /// <summary>
    /// Everything traded on the exchange has the same kind of key, because managers disagree about the type: the
    /// same unit appears as a common share, for instance. Only the code can be trusted.
    /// </summary>
    private IdentifiedAsset Share(CdaLine line, AssetType type)
    {
        var ticker = FindTicker(line.Code) ?? FindTicker(line.Description);
        if (line.IssuerCnpj is { } issuer && IsQuota(issuer, ticker, line.Fund))
        {
            return Fund(issuer, line) with { Code = ticker };
        }

        if (ticker is not null)
        {
            return new IdentifiedAsset(AssetKey.Equity(ticker), type, ticker, line.Description);
        }

        return FindForeignTicker(line.Description) is { } foreign
            ? foreign
            : new IdentifiedAsset(AssetKey.Create("EQUITY", line.Code, line.Description, line.IssuerCnpj?.Value), type, Name: line.Description);
    }

    /// <summary>
    /// The CNPJ of the issuer tells a quota from a share. A fund does not hold itself: the ones that invest in
    /// companies sometimes write their own CNPJ next to the shares.
    /// </summary>
    private bool IsQuota(Cnpj issuer, string? ticker, Cnpj holder) =>
        issuer != holder
        && (ticker is null || QuotaTicker().IsMatch(ticker))
        && (funds.ContainsKey(issuer) || heldFunds.Contains(issuer));

    private IdentifiedAsset FundQuota(CdaLine line) => line.IssuerCnpj is { } cnpj
        ? Fund(cnpj, line)
        : new IdentifiedAsset(AssetKey.Create("FUND", line.IssuerName ?? line.Description), AssetType.Fund, Name: line.IssuerName ?? line.Description);

    /// <summary>
    /// CVM tells which funds are ETFs. Managers cannot be trusted: they file dozens of Fiagros as "Fundos de Índice".
    /// </summary>
    private IdentifiedAsset Fund(Cnpj cnpj, CdaLine line)
    {
        var fund = funds.GetValueOrDefault(cnpj);
        return new IdentifiedAsset(
            AssetKey.Fund(cnpj),
            fund is { IsEtf: true } ? AssetType.Etf : AssetType.Fund,
            Name: fund?.Name ?? line.IssuerName ?? line.Description);
    }

    private static IdentifiedAsset GovernmentBond(CdaLine line) => new(
        line.Code is { } code
            ? AssetKey.Bond(code, line.MaturityDate)
            : AssetKey.Create("BOND", line.Description, AssetKey.Text(line.MaturityDate)),
        AssetType.GovernmentBond,
        line.Code,
        line.Description);

    private static IdentifiedAsset Debenture(CdaLine line) =>
        (line.Code ?? FindDebentureCode(line.Description)) is { } code
            ? new IdentifiedAsset(AssetKey.Debenture(code), AssetType.Debenture, code, line.Description)
            : Credit("DEBENTURE", AssetType.Debenture, line);

    /// <summary>
    /// The code of the exchange already tells a call from a put. Without it only the type does, because the text may
    /// be just the name of the company.
    /// </summary>
    private static IdentifiedAsset Option(CdaLine line)
    {
        if (line.Code is not null)
        {
            return Derivative("OPTION", AssetType.Option, line);
        }

        return DerivativeCode.FindOption(line.Description) is { } option
            ? new IdentifiedAsset(AssetKey.Create("OPTION", option.Code, AssetKey.Text(option.MaturityDate)), AssetType.Option, option.Code, line.Description)
            : new IdentifiedAsset(
                AssetKey.Create("OPTION", line.SecurityType, line.Description, AssetKey.Text(line.MaturityDate)), AssetType.Option, Name: line.Description);
    }

    private static IdentifiedAsset Future(CdaLine line) =>
        (DerivativeCode.FindFuture(line.Code) ?? DerivativeCode.FindFuture(line.Description)) is { } code
            ? new IdentifiedAsset(AssetKey.Create("FUTURE", code), AssetType.Future, code, line.Description)
            : Derivative("FUTURE", AssetType.Future, line);

    private static IdentifiedAsset Derivative(string prefix, AssetType type, CdaLine line) => new(
        AssetKey.Create(prefix, line.Code ?? line.Description, AssetKey.Text(line.MaturityDate)), type, line.Code, line.Description);

    /// <summary>
    /// The ticker identifies what is traded abroad. The rest needs the name too, because the same code, such as
    /// "1" or "82", stands for many assets. The date only means something in bonds and derivatives: in the others
    /// it is made up, and changes from one lot to the next.
    /// </summary>
    private static IdentifiedAsset Foreign(CdaLine line)
    {
        var name = WithoutQuantity(line.IssuerName ?? line.Description, line.Quantity);
        var hasMaturity = line.SecurityType is "Bonds e Treasury" or "Título da Dívida Externa" or "Contrato Futuro" or "SWAP"
            || line.SecurityType.StartsWith("Opção", StringComparison.Ordinal);
        if (hasMaturity)
        {
            return new IdentifiedAsset(
                AssetKey.Create("FOREIGN", line.Code, name, AssetKey.Text(line.MaturityDate)), AssetType.Foreign, Name: name);
        }

        if (FindForeignTicker(name) is { } asset)
        {
            return asset;
        }

        return line.Code is not null && ForeignTicker().Match(line.Code) is { Success: true } match
            ? new IdentifiedAsset(AssetKey.Foreign(match.Groups["ticker"].Value), AssetType.Foreign, match.Groups["ticker"].Value, name)
            : new IdentifiedAsset(AssetKey.Create("FOREIGN", line.Code, name), AssetType.Foreign, Name: name);
    }

    /// <summary>Deposits and credit have no code: issuer, maturity and rate tell one from another.</summary>
    private static IdentifiedAsset Credit(string prefix, AssetType type, CdaLine line)
    {
        var key = AssetKey.Create(
            prefix,
            line.SecurityType,
            line.Description,
            line.IssuerCnpj?.Value ?? line.IssuerName,
            AssetKey.Text(line.MaturityDate),
            line.IndexCode,
            Text(line.IndexPercentage),
            Text(line.Spread),
            Text(line.FixedRate));
        return new IdentifiedAsset(key, type, Name: line.Description);

        static string Text(decimal? value) => value?.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static bool HasQuantity(AssetType type) =>
        type is not (AssetType.Repo or AssetType.Cash or AssetType.Receivable or AssetType.Payable or AssetType.Swap);

    private static string? FindTicker(string? text) =>
        text is not null && Ticker().Match(text) is { Success: true } match ? match.Groups["ticker"].Value : null;

    private static string? FindDebentureCode(string? text) =>
        text is not null && DebentureCode().Match(text) is { Success: true } match ? match.Value : null;

    /// <summary>Some managers write the ticker in the name: "VT US Equity" or "NVDA US - NVIDIA CORP".</summary>
    private static IdentifiedAsset? FindForeignTicker(string? name)
    {
        if (name is null || ForeignTickerInName().Match(name) is not { Success: true } match)
        {
            return null;
        }

        var ticker = match.Groups["ticker"].Value.ToUpperInvariant();
        var realName = match.Groups["name"].Value;
        return new IdentifiedAsset(AssetKey.Foreign(ticker), AssetType.Foreign, ticker, realName.Length > 0 ? realName : null);
    }

    /// <summary>"BROADCOM INC - 67487" is the name and the quantity, which changes from fund to fund.</summary>
    private static string? WithoutQuantity(string? name, decimal? quantity)
    {
        if (name is null || TrailingNumber().Match(name) is not { Success: true } match)
        {
            return name;
        }

        var isQuantity = decimal.TryParse(match.Groups["number"].Value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, Brazil, out var number)
            && Math.Abs(number - (quantity ?? 0)) < 1;
        return isQuantity ? name[..match.Index].TrimEnd() : name;
    }

    /// <summary>PETR4, BPAC11, M1TA34. The code may be in the middle of a text ("Ações - WEGE3").</summary>
    [GeneratedRegex(@"(?<![A-Z0-9])(?<ticker>[A-Z][A-Z0-9]{3}\d{1,2})[TF]?(?![A-Z0-9])", Options, TimeoutInMilliseconds)]
    private static partial Regex Ticker();

    /// <summary>
    /// BOVA11, HGLG13. A fund never trades as PETR4 or AURA33, even when a manager files a quota with the CNPJ of
    /// that company.
    /// </summary>
    [GeneratedRegex(@"^.{4}[12]\d?$", Options, TimeoutInMilliseconds)]
    private static partial Regex QuotaTicker();

    [GeneratedRegex(@"(?<![A-Z0-9])[A-Z][A-Z0-9]{3}[A-Z0-9]\d(?![A-Z0-9])", Options, TimeoutInMilliseconds)]
    private static partial Regex DebentureCode();

    /// <summary>IAU, IAU US, IAU US EQUITY, and BRK/B for the class B shares of BRK.</summary>
    [GeneratedRegex($@"^(?<ticker>[A-Z]{{1,5}}(/[A-Z]{{1,2}})?)([ .]+({ForeignExchanges})( EQUITY)?)?$", Options, TimeoutInMilliseconds)]
    private static partial Regex ForeignTicker();

    [GeneratedRegex($@"^(?<ticker>[A-Z]{{1,5}}(/[A-Z]{{1,2}})?) ({ForeignExchanges})( EQUITY)?( - (?<name>.+))?$", Options | RegexOptions.IgnoreCase, TimeoutInMilliseconds)]
    private static partial Regex ForeignTickerInName();

    [GeneratedRegex(@"\s*-\s*(?<number>\d[\d.]*(,\d+)?)$", Options, TimeoutInMilliseconds)]
    private static partial Regex TrailingNumber();
}
