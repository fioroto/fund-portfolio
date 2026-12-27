using System.Text.RegularExpressions;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>
/// Names what is traded abroad. Many managers write a number in the place of the name, so a ticker takes the name
/// that the other funds give to it, and what has no ticker is known by its code.
/// </summary>
internal static partial class ForeignNamer
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase;
    private const int TimeoutInMilliseconds = 1000;
    private const int ShortestName = 3;

    public static NamedAsset Name(AssetKey key, Declarations said)
    {
        var ticker = said.MostCommon(declaration => declaration.AssetCode);
        var name = FindName(ticker, said) ?? (ticker is null ? FindNameInCode(key) : null);
        var kind = FindKind(name, said.MostCommon(declaration => declaration.SecurityType == "Outros" ? null : declaration.SecurityType)) + " no exterior";
        return new NamedAsset(
            key,
            AssetType.Foreign,
            name is null ? ticker ?? Wording.Capitalize(kind) : TitleCase.Apply(name),
            Wording.Join(ticker, name is null && ticker is null ? "nome não informado" : kind, Wording.Maturity(key.MaturityDate)))
        {
            AssetCode = ticker,
            MaturityDate = key.MaturityDate,
            Country = said.MostCommon(declaration => declaration.Country) is { } country ? TitleCase.Apply(country) : null,
            IsIdentified = (name ?? ticker) is not null,
        };
    }

    /// <summary>
    /// The most common name, among those that say "ETF" if there are any. Without this preference MCHI, an ETF of
    /// Chinese shares, would take the name of another ETF, which one manager gives to it in many funds.
    /// </summary>
    private static string? FindName(string? ticker, Declarations said) =>
        said.MostCommon(declaration => Clean(declaration.DeclaredName, ticker) is { } name && name.Split(' ').Contains("ETF", StringComparer.Ordinal) ? name : null)
        ?? said.MostCommon(declaration => Clean(declaration.DeclaredName, ticker));

    /// <summary>The code in the key, unless it says as little as the name. A long key has a hash in the place of it.</summary>
    private static string? FindNameInCode(AssetKey key) =>
        CodeInKey().Match(key.Value) is { Success: true } match ? Clean(match.Groups["code"].Value, ticker: null) : null;

    /// <summary>The name inside the text, or null when the text is a number, a placeholder or the ticker again.</summary>
    private static string? Clean(string? text, string? ticker)
    {
        if (text is null)
        {
            return null;
        }

        var name = Trailer().Replace(Leader().Replace(WithoutLostCharacters(text.ToUpperInvariant()), string.Empty), string.Empty).Trim();
        if (OffshoreCode().Match(name) is { Success: true } offshore)
        {
            name = offshore.Groups["name"].Success ? offshore.Groups["name"].Value : offshore.Groups["code"].Value;
        }

        var isUseless = name.Length < ShortestName
            || Placeholder().IsMatch(name)
            || (ticker is null ? CutBrokerName().IsMatch(name) : name.Split(' ').Contains(ticker, StringComparer.Ordinal) && name.Split(' ').Length <= ShortestName)
            || (ticker is not null && name.Contains("OFFSHORE", StringComparison.Ordinal));
        return isUseless ? null : name;
    }

    /// <summary>The file has a question mark where the manager typed "®" or a long dash: "NASDAQ-100? HIGH INCOME", "HBAR ? HEDERA".</summary>
    private static string WithoutLostCharacters(string text) =>
        text.Replace(" ? ", " - ", StringComparison.Ordinal).Replace("? ", " ", StringComparison.Ordinal);

    private static string FindKind(string? name, string? securityType) => securityType switch
    {
        _ when name is not null && (Etf().IsMatch(name) || EtfBrand().IsMatch(name)) => "ETF",
        "Fundos Offshore" => "fundo",
        "Bonds e Treasury" or "Título da Dívida Externa" => "título",
        "Contrato Futuro" => "futuro",
        "SWAP" => "swap",
        not null when securityType.StartsWith("Opção", StringComparison.Ordinal) => "opção",
        "Depository Receipt no Exterior(DR)" or "Certificado de depósito de ações" => "ação",
        not null when securityType.StartsWith("Ação", StringComparison.Ordinal) => "ação",
        _ => "ativo",
    };

    [GeneratedRegex(@"\b(ETF|UCITS)\b", Options, TimeoutInMilliseconds)]
    private static partial Regex Etf();

    /// <summary>Managers of ETFs whose funds do not always say "ETF" in the name, such as "ISHARES GOLD TRUST".</summary>
    [GeneratedRegex(@"\b(ISHARES|SPDR|VANGUARD|INVESCO|VANECK|WISDOMTREE|KRANESHARES|DIREXION|PROSHARES|GLOBAL X|GRAYSCALE|XTRACKERS)\b", Options, TimeoutInMilliseconds)]
    private static partial Regex EtfBrand();

    /// <summary>"COTA IGV US - ISHARES NORTH AMERICAN TECH", "OFFSHORE - ABSOLUTE HEDGE".</summary>
    [GeneratedRegex(@"^(COTA [A-Z]+( [A-Z]{2})? - |OFFSHORE - )", Options, TimeoutInMilliseconds)]
    private static partial Regex Leader();

    /// <summary>
    /// "... - KYG376981000 - NAV": from the ISIN on, nothing is part of the name. Nor are quantities, the currency, what
    /// tells one company from another of the same name, as in "WALT DISNEY CO/THE" and "XYLEM INC/NY", and where the
    /// price of a coin comes from, as in "HYPE USD DFI".
    /// </summary>
    [GeneratedRegex(@"(\s+-\s+([A-Z]{2}[A-Z0-9]{9}[0-9]( - .*)?|[0-9]{3,}|USD)|/(THE|CAN|[A-Z]{2})|(?<=^\S+ USD) [A-Z0-9]{3})$", Options, TimeoutInMilliseconds)]
    private static partial Regex Trailer();

    /// <summary>"HOTEL LISBOA" in FOREIGN|HOTEL LISBOA|*** A DEFINIR ***.</summary>
    [GeneratedRegex(@"^FOREIGN\|(?<code>[^|]{1,20})(\||$)", Options, TimeoutInMilliseconds)]
    private static partial Regex CodeInKey();

    /// <summary>"3ITAQUEF - I QUEBEC FIX INC SP - KYG497694441 - ITAU": code, name, ISIN and manager.</summary>
    [GeneratedRegex(@"^3(?<code>[A-Z][A-Z0-9]{3,8})( - (?<name>[^-].*?))?( - .*)?$", Options, TimeoutInMilliseconds)]
    private static partial Regex OffshoreCode();

    /// <summary>A number, a count, a field that nobody filled in, any coin, or a Brazilian fund: no fund based here trades abroad.</summary>
    [GeneratedRegex(@"^[\d. ]+$|^OUTROS_\d+$|A DEFINIR|^CRIPTO$|\bFUNDO\b", Options, TimeoutInMilliseconds)]
    private static partial Regex Placeholder();

    /// <summary>A single word cut at twelve letters is the broker, and not the asset.</summary>
    [GeneratedRegex("^[A-Z]{12}$", Options, TimeoutInMilliseconds)]
    private static partial Regex CutBrokerName();
}
