using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Names debentures, bank deposits and private credit: what the paper is and who owes the money.</summary>
internal sealed class CreditNamer(CompanyDirectory companies)
{
    /// <summary>How each type of CVM is called on the screen. The others already come as they are known, such as CRA.</summary>
    private static readonly Dictionary<string, string> Kinds = new(StringComparer.Ordinal)
    {
        ["CDB/ RDB"] = "CDB",
        ["CDB Vinculado"] = "CDB",
        ["Letra de Câmbio/ Letra Hipotecária/ Letra Imobiliária"] = "Título bancário",
        ["Certificado de recebíveis imobiliários"] = "CRI",
        ["Outros Certificados de Recebíveis"] = "Certificado de recebíveis",
        ["Nota Promissória/ Commercial Paper/ Export Note"] = "Nota comercial",
    };

    public NamedAsset NameDebenture(AssetKey key, Declarations said)
    {
        var code = said.MostCommon(declaration => declaration.AssetCode);
        var isin = said.MostCommon(declaration => declaration.Isin);
        var issuer = ((code is null ? null : companies.FindByCode(code, isin)) ?? companies.FindIssuer(said))?.Name;
        var maturityDate = said.MostCommon(declaration => declaration.MaturityDate) ?? FreeText.FindDate(said.MostCommon(declaration => declaration.DeclaredName));
        return new NamedAsset(
            key,
            AssetType.Debenture,
            $"Debênture {issuer ?? code ?? "não identificada"}",
            Wording.Join(issuer is null ? null : code, code is null ? FindRate(said) : null, Wording.Maturity(maturityDate)))
        {
            AssetCode = code,
            Isin = isin,
            Issuer = issuer,
            MaturityDate = maturityDate,
            IsIdentified = (issuer ?? code) is not null,
        };
    }

    public NamedAsset NameDepositOrCredit(AssetKey key, Declarations said)
    {
        var kind = said.MostCommon(declaration => declaration.SecurityType) switch
        {
            null or "Outros" => said.Type == AssetType.BankDeposit ? "Título bancário" : "Título de crédito",
            var type => Kinds.GetValueOrDefault(type, type),
        };
        var issuer = companies.FindIssuer(said)?.Name;
        var maturityDate = said.MostCommon(declaration => declaration.MaturityDate);
        return new NamedAsset(
            key,
            said.Type,
            issuer is null ? kind : $"{kind} {issuer}",
            Wording.Join(issuer is null ? "emissor não informado" : null, FindRate(said), Wording.Maturity(maturityDate)))
        {
            Issuer = issuer,
            MaturityDate = maturityDate,
            IsIdentified = issuer is not null,
        };
    }

    /// <summary>The rate is part of the key of these assets, so all the declarations agree on it.</summary>
    private static string? FindRate(Declarations said) => said.MostCommon(declaration =>
        InterestRate.Describe(declaration.IndexCode, declaration.IndexPercentage, declaration.Spread, declaration.FixedRate));
}
