using System.Text.RegularExpressions;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Shortens the name of a fund, which at CVM carries what the fund is in law.</summary>
internal static partial class FundName
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase;
    private const int TimeoutInMilliseconds = 1000;
    private const int ShortestName = 2;

    /// <summary>What the law calls a fund, and what may start the part that has to go.</summary>
    private const string Fund =
        @"FUNDOS?|FDOS?|FIS?|FIFE?|FIC|FICFIF?|FIM|FIA|CIC|CI|FIDCS?|FICFIDC|FIIS?|FIPS?|FIAGRO|CLASSES?( [UÚ]NICA| [A-Z](?= D[AEO] ))?|IE|INVESTIMENTOS? [ND]O ?EXTERIOR|INVEST(IMENTOS?)?( FINANCEIROS?)?(?= EM (INFRA|COTAS|A[CÇ][OÕ]ES))|" + Liability;

    /// <summary>What the law says about it.</summary>
    private const string Attribute =
        @"INVESTIMENTO(S|EM)?|INVEST|INV|INCENTIV(ADOS?)?(?= DE INV)|FINANCEIROS?|COTAS|DIREITOS CREDIT[OÓ]RIOS|IMOBILI[AÁ]RIOS?|IMOB|PARTICIPA[CÇ][OÕ]ES|[IÍ]NDICE|LIMITAD[AO]|LTDA|CADEIAS (PRODUTIVAS )?AGROINDUSTRIAIS|CADEIAS PRODUTIVAS( D[OE] AGRONEG[OÓ]CIO)?|CADEIAS DO AGRONEG[OÓ]CIO";

    /// <summary>
    /// "RESPONSABILIDADE LIMITADA", which managers shorten, misspell ("RESPOSABILIDADE") and leave in half, when the
    /// name reaches a hundred letters.
    /// </summary>
    private const string Liability = @"(R?RESP(?!ONS[AÁ]VE)|REPONS)\w*\.?( ?I?LI(M\w*)?| ?LTDA)?|RES LIMITADA|RL";

    private const string Link = @"([\s.,()\-–]+(DE|DO|DA|DOS|DAS|EM|NAS|NO|E))*[\s.,()\-–]+";

    /// <summary>"ISHARES IBOVESPA CLASSE DE ÍNDICE - RESPONSABILIDADE LIMITADA" is "iShares Ibovespa".</summary>
    public static string WithoutLegalPart(string name)
    {
        var shorter = Spaces().Replace(LegalPart().Replace(name, " "), " ").Trim(' ', '-', '–', '.', ',');
        return TitleCase.Apply(shorter.Length >= ShortestName ? shorter : name);
    }

    /// <summary>The words may come in any order. One ETF has "CLASSE DE ÍNDICE" glued to its name: "USD-BRLCLASSE DE ÍNDICE".</summary>
    [GeneratedRegex($@"((?<![\p{{L}}\p{{N}}&])|(?=CLASSE DE ÍNDICE))((DE|DO|EM|NAS)\s+)*({Fund})({Link}({Fund}|{Attribute}))*(?![\p{{L}}\p{{N}}])\.?(\s+(DE|DO|DA|EM)(?=\s))?", Options, TimeoutInMilliseconds)]
    private static partial Regex LegalPart();

    [GeneratedRegex(@"[\s\-–]*\s[\s\-–]*", Options, TimeoutInMilliseconds)]
    private static partial Regex Spaces();
}
