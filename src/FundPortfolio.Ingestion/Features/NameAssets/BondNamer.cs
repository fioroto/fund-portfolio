using System.Globalization;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Names government bonds. The code says which bond it is, and the maturity says which issue.</summary>
internal static class BondNamer
{
    private const string Issuer = "Tesouro Nacional";

    /// <summary>The names that the Treasury uses with the public, by SELIC code.</summary>
    private static readonly Dictionary<string, (string Name, string TechnicalName)> Bonds = new(StringComparer.Ordinal)
    {
        ["210100"] = ("Tesouro Selic", "LFT"),
        ["760199"] = ("Tesouro IPCA+ com juros semestrais", "NTN-B"),
        ["100000"] = ("Tesouro Prefixado", "LTN"),
        ["950199"] = ("Tesouro Prefixado com juros semestrais", "NTN-F"),
        ["770100"] = ("Tesouro IGP-M+ com juros semestrais", "NTN-C"),
    };

    public static NamedAsset Name(AssetKey key, Declarations said)
    {
        var code = said.MostCommon(declaration => declaration.AssetCode);
        var (name, technicalName) = Find(code) ?? (TitleCase.Apply(said.MostCommon(declaration => declaration.DeclaredName) ?? "Título público"), "Título público");
        return new NamedAsset(key, AssetType.GovernmentBond, Issue(name, key.MaturityDate), technicalName)
        {
            AssetCode = code,
            Isin = said.MostCommon(declaration => declaration.Isin),
            Issuer = Issuer,
            MaturityDate = key.MaturityDate,
        };
    }

    /// <summary>The name of a bond that the text of another asset mentions.</summary>
    public static string? Find(string code, DateOnly? maturityDate) => Find(code) is { } bond ? Issue(bond.Name, maturityDate) : null;

    private static (string Name, string TechnicalName)? Find(string? code) =>
        code is not null && Bonds.TryGetValue(code, out var bond) ? bond : null;

    private static string Issue(string name, DateOnly? maturityDate) =>
        maturityDate is null ? name : string.Create(CultureInfo.InvariantCulture, $"{name} {maturityDate:dd/MM/yyyy}");
}
