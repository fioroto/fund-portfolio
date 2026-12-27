using System.Text.RegularExpressions;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Chooses the name of an issuer that is not a public company, out of what the funds call it.</summary>
internal static partial class IssuerName
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase;
    private const int TimeoutInMilliseconds = 1000;

    /// <summary>The systems of the managers cut the names at these sizes: "BANCO C6 CONSIG".</summary>
    private static readonly int[] CutLengths = [15, 30];

    public static string? Choose(Declarations said)
    {
        if (said.MostCommon(declaration => Clean(declaration.IssuerName)) is not { } name)
        {
            return null;
        }

        var isCut = said.MostCommon(declaration => Clean(declaration.IssuerName) == name && CutLengths.Contains(declaration.IssuerName!.Length) ? name : null) is not null;
        var whole = isCut
            ? said.MostCommon(declaration => Clean(declaration.IssuerName) is { } other && other.Length > name.Length && other.StartsWith(name, StringComparison.Ordinal) ? other : null)
            : null;
        return TitleCase.Apply(whole ?? name);
    }

    private static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Undefined().IsMatch(text))
        {
            return null;
        }

        var name = CompanyName.WithoutLegalForm(Activity().Replace(text.ToUpperInvariant(), string.Empty));
        return name.Length > 0 ? name : null;
    }

    /// <summary>What a manager writes when nobody filled in the issuer. In some files the accents became question marks.</summary>
    [GeneratedRegex(@"^\W*A DEFINIR|^SEM DEFINI", Options, TimeoutInMilliseconds)]
    private static partial Regex Undefined();

    /// <summary>
    /// What the issuer does, or what it was called: "PORTOSEG S/A - CREDITO, FINANCIAMENTO E INVESTIMENTO", "MERCADO
    /// CREDITO SO. CR. FINAN. E IN", "NBC BANK BRASIL SA BANCO MULTIPLO", "BCO ORIGINAL AGRONEG - EX JBS BCO S".
    /// </summary>
    [GeneratedRegex(@"\s*[-–,]\s*((SOCIEDADE|COOPERATIVA|COOP|SOC)\.? DE )?(CR[EÉ]D(ITO)?\b|FINANC|EX ).*$|\s+(SO|SOC|SOCIEDADE)\b\.? (DE )?CR.*$|[\s\-–]+BANCO M[UÚ]LTIPLO$", Options, TimeoutInMilliseconds)]
    private static partial Regex Activity();
}
