using System.Globalization;
using System.Text.RegularExpressions;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Names options, futures, forwards and swaps after what they are about.</summary>
internal sealed partial class DerivativeNamer(CompanyDirectory companies, FundDirectory funds)
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase;
    private const int TimeoutInMilliseconds = 1000;
    private const int IssuerCodeLength = 4;
    private const int MonthCodeLength = 3;
    private const string OtherIndex = "999";

    /// <summary>The letter of each month in the code of a future, from January to December.</summary>
    private const string MonthLetters = "FGHJKMNQUVXZ";

    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly Dictionary<string, string> FutureUnderlyings = new(StringComparer.Ordinal)
    {
        ["DI1"] = "DI",
        ["DAP"] = "cupom de IPCA",
        ["DDI"] = "cupom cambial",
        ["DOL"] = "dólar",
        ["WDO"] = "dólar",
        ["IND"] = "Ibovespa",
        ["WIN"] = "Ibovespa",
        ["BRI"] = "IBrX-50",
        ["ISP"] = "S&P 500",
        ["WSP"] = "S&P 500",
        ["T10"] = "Treasury de 10 anos",
        ["BIT"] = "bitcoin",
        ["GLD"] = "ouro",
        ["BGI"] = "boi gordo",
        ["CCM"] = "milho",
        ["ICF"] = "café",
        ["SJC"] = "soja",
        ["EUP"] = "euro",
        ["GBR"] = "libra",
        ["JAP"] = "iene",
        ["AUS"] = "dólar australiano",
        ["CAN"] = "dólar canadense",
        ["CNH"] = "iuan",
        ["MEX"] = "peso mexicano",
        ["SWI"] = "franco suíço",
        ["ESX"] = "Euro Stoxx 50",
        ["VIX"] = "VIX",
        ["SCS"] = "swap cambial",
    };

    private static readonly Dictionary<string, string> OptionIndexes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CPM"] = "Copom",
        ["IDI"] = "IDI",
        ["DOL"] = "dólar",
        ["IBOV"] = "Ibovespa",
        ["BOVESPA"] = "Ibovespa",
        ["ISP"] = "S&P 500",
    };

    private static readonly Dictionary<string, string> SwapIndexes = new(StringComparer.Ordinal)
    {
        ["DI1"] = "DI",
        ["DOL"] = "dólar",
        ["PRE"] = "prefixado",
        ["IAP"] = "IPCA",
        ["IGM"] = "IGP-M",
        [OtherIndex] = "outro índice",
    };

    public NamedAsset NameOption(AssetKey key, Declarations said)
    {
        var kind = said.MostCommon(declaration => declaration.SecurityType) ?? "Opção";
        var code = said.MostCommon(declaration => declaration.AssetCode);
        var text = said.MostCommon(declaration => declaration.DeclaredName) is { } declared ? OptionWords().Replace(declared, string.Empty) : null;
        var underlying = (code is null ? null : FindUnderlying(code)) ?? (text is null ? null : FindIndex(text));
        var name = underlying ?? code ?? (text is null ? null : companies.FindByName(text)?.Name ?? NameUnderlying(text));
        return new NamedAsset(
            key,
            AssetType.Option,
            name is null ? kind : $"{kind} {name}",
            Wording.Join(underlying is null ? null : code ?? text, Wording.Maturity(key.MaturityDate)))
        {
            AssetCode = code,
            Isin = said.MostCommon(declaration => declaration.Isin),
            MaturityDate = key.MaturityDate,
            IsIdentified = name is not null,
        };
    }

    public NamedAsset NameFuture(AssetKey key, Declarations said)
    {
        var code = said.MostCommon(declaration => declaration.AssetCode);
        if (code is null || ContractCode().Match(code) is not { Success: true } contract)
        {
            return NameFutureByText(key, code, said.MostCommon(declaration => declaration.DeclaredName) ?? code);
        }

        var underlying = FutureUnderlyings.GetValueOrDefault(contract.Groups["underlying"].Value)
            ?? (code.Length > IssuerCodeLength + MonthCodeLength ? FindUnderlying(code) : null);
        return new NamedAsset(
            key,
            AssetType.Future,
            underlying is null ? $"Futuro {code}" : $"Futuro de {underlying}",
            Wording.Join(underlying is null ? null : code, DescribeMonth(contract)))
        {
            AssetCode = code,
            Isin = said.MostCommon(declaration => declaration.Isin),
        };
    }

    /// <summary>Without a code of the exchange, or with something else in its place, the text says what the future is about.</summary>
    private static NamedAsset NameFutureByText(AssetKey key, string? code, string? text)
    {
        var contract = text is not null && ContractInText().Match(text) is { Success: true } match ? match.Groups["contract"].Value : string.Empty;
        var name = FutureUnderlyings.TryGetValue(contract, out var underlying)
            ? $"de {underlying}"
            : text is null ? "não identificado" : FreeText.ToName(text);
        return new NamedAsset(key, AssetType.Future, $"Futuro {name}") { AssetCode = code, IsIdentified = text is not null };
    }

    public NamedAsset NameForward(AssetKey key, Declarations said)
    {
        var code = said.MostCommon(declaration => declaration.AssetCode);
        var name = code is null ? FindForwardUnderlying(said) : FindUnderlying(code) ?? code;
        return new NamedAsset(
            key,
            AssetType.Forward,
            name is null ? "Operação a termo" : $"Termo {name}",
            name is null ? null : Wording.Join(code, "operação a termo"))
        {
            AssetCode = code,
            IsIdentified = name is not null,
        };
    }

    public static NamedAsset NameSwap(AssetKey key, Declarations said)
    {
        var sides = said.MostCommon(declaration => declaration.DeclaredName)?.Split(" X ", StringSplitOptions.TrimEntries) ?? [];
        var isIdentified = sides.Any(side => side != OtherIndex);
        return new NamedAsset(
            key,
            AssetType.Swap,
            isIdentified ? $"Swap {string.Join(" x ", sides.Select(side => SwapIndexes.GetValueOrDefault(side, side)))}" : "Swap")
        {
            IsIdentified = isIdentified,
        };
    }

    /// <summary>
    /// The code or the name in the text comes first. The issuer comes last: some managers write the exchange there,
    /// since it stands between the two sides.
    /// </summary>
    private string? FindForwardUnderlying(Declarations said)
    {
        if (said.MostCommon(declaration => declaration.DeclaredName) is not { } text)
        {
            return companies.FindIssuer(said)?.Name;
        }

        if (BondInText().Match(text) is { Success: true } bond && BondNamer.Find(bond.Groups["code"].Value, FreeText.FindDate(text)) is { } bondName)
        {
            return bondName;
        }

        var code = CodeInText().Match(text) is { Success: true } match ? match.Groups["code"].Value : null;
        return (code is null ? null : FindUnderlying(code))
            ?? (said.MostCommon(declaration => declaration.IssuerCnpj) is { } cnpj ? funds.FindByCnpj(cnpj)?.Name : null)
            ?? companies.FindByName(text)?.Name
            ?? code
            ?? companies.FindIssuer(said)?.Name
            ?? (text.Contains("A TERMO", StringComparison.OrdinalIgnoreCase) ? null : NameUnderlying(text));
    }

    /// <summary>The first four letters of an option are those of the share: PETRI407 is about PETR4.</summary>
    private string? FindUnderlying(string code) =>
        FindIndex(code) ?? companies.FindByCode(code, isin: null)?.Name ?? funds.FindByTicker(code)?.Name;

    private static string? FindIndex(string text) => IndexInText().Match(text) is { Success: true } match ? OptionIndexes[match.Value] : null;

    private static string NameUnderlying(string text) =>
        text.Contains("FUNDO", StringComparison.OrdinalIgnoreCase) ? FundName.WithoutLegalPart(text) : FreeText.ToName(text);

    /// <summary>DI1F28 matures in January 2028.</summary>
    private static string DescribeMonth(Match contract)
    {
        var month = MonthLetters.IndexOf(contract.Groups["month"].Value, StringComparison.Ordinal) + 1;
        var year = 2000 + int.Parse(contract.Groups["year"].Value, CultureInfo.InvariantCulture);
        return string.Create(Brazil, $"vence em {new DateOnly(year, month, 1):MMMM 'de' yyyy}");
    }

    /// <summary>"Opção s/disp./Índice - IDIOPDFVDD", "FV84 - Opcao de Compra". In some files the accents are gone.</summary>
    [GeneratedRegex(@"^OP.{1,2}O (S/DISP\./.*|DE COPOM) - | - OP.{1,2}O DE (COMPRA|VENDA)$", Options, TimeoutInMilliseconds)]
    private static partial Regex OptionWords();

    /// <summary>"CPMCQV84 QV84" is about the next decision on interest rates, and "OPD IDI/NVF1" about the index of the DI rate.</summary>
    [GeneratedRegex(@"\b(CPM|IDI|DOL|IBOV|BOVESPA|ISP)", Options, TimeoutInMilliseconds)]
    private static partial Regex IndexInText();

    /// <summary>DI1F28, PETRPZ26: what is traded, the letter of the month and the year.</summary>
    [GeneratedRegex("^(?<underlying>.+)(?<month>[FGHJKMNQUVXZ])(?<year>[0-9]{2})$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeoutInMilliseconds)]
    private static partial Regex ContractCode();

    /// <summary>"Futuro / Ibovespa - FUT IND".</summary>
    [GeneratedRegex(@"\bFUT (?<contract>[A-Z0-9]{3})$", Options, TimeoutInMilliseconds)]
    private static partial Regex ContractInText();

    /// <summary>
    /// "LFT REF / COD SELIC: 210100 / ISIN: BRSTNCLF1RW2 / 01/06/2031", "COMPRA A TERMO A RECEBER - MF SECRETARIA DO
    /// TESOURO NACIONAL - 760199".
    /// </summary>
    [GeneratedRegex(@"(COD SELIC: | - )(?<code>\d{6})\b", Options, TimeoutInMilliseconds)]
    private static partial Regex BondInText();

    /// <summary>"TERM3/BPAN/160217/230226/59285411000113", "VENDA A TERMO A RECEBER - RUMO S.A - RUMOB5".</summary>
    [GeneratedRegex(@"^(TERM\d|DEB[A-Z0-9])/(?<code>[A-Z0-9]{4})/| - (?<code>[A-Z]{4}[A-Z0-9]{2})$", Options, TimeoutInMilliseconds)]
    private static partial Regex CodeInText();
}
