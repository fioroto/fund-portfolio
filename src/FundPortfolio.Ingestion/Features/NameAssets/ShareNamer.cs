using System.Globalization;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Names what trades on the Brazilian exchange: shares, units, BDRs, rights, and quotas known only by the ticker.</summary>
internal sealed class ShareNamer(CompanyDirectory companies, FundDirectory funds)
{
    private const int IssuerCodeLength = 4;

    public NamedAsset Name(AssetKey key, Declarations said)
    {
        if (said.MostCommon(declaration => declaration.AssetCode) is not { } code)
        {
            return NameWithoutCode(key, said);
        }

        var isin = said.MostCommon(declaration => declaration.Isin);
        var (type, description) = Classify(code, said);
        if (type is AssetType.Unit or AssetType.SubscriptionRight && funds.FindByTicker(code) is { } fund)
        {
            return type == AssetType.Unit
                ? NameQuota(key, fund, code) with { Isin = isin }
                : new NamedAsset(key, type, fund.Name, $"{code}, {description}") { AssetCode = code, Isin = isin };
        }

        var shortName = CompanyDirectory.FindShortNames(said) is [var latest, ..] ? latest : null;
        if (type == AssetType.Bdr)
        {
            var issuer = shortName is null ? null : TitleCase.Apply(shortName);
            return new NamedAsset(key, type, issuer ?? code, $"{code}, {description}") { AssetCode = code, Isin = isin, Issuer = issuer };
        }

        var company = companies.FindByCode(code, isin);
        return new NamedAsset(key, type, company?.Name ?? (shortName is null ? code : TitleCase.Apply(CompanyName.WithoutLegalForm(shortName))), $"{code}, {description}")
        {
            AssetCode = code,
            Isin = isin,
            Issuer = company?.Name,
            Sector = type is AssetType.Stock or AssetType.Unit ? company?.Sector : null,
        };
    }

    public static NamedAsset NameQuota(AssetKey key, Fund fund, string? code) => new(
        key,
        fund.Type,
        fund.Name,
        (code, fund.Type) switch
        {
            (not null, _) => $"{code}, {fund.Kind}",
            (null, AssetType.Etf) => fund.Kind,
            _ => $"Cota de {fund.Kind}",
        })
    {
        AssetCode = code,
        HeldFundCnpj = fund.Cnpj,
    };

    /// <summary>
    /// The number at the end of the code tells what the paper is. Managers cannot be trusted: the same unit is filed
    /// as a common share by some and as a subscription receipt by others.
    /// </summary>
    private static (AssetType Type, string Description) Classify(string code, Declarations said)
    {
        var suffix = int.Parse(code[IssuerCodeLength..], CultureInfo.InvariantCulture);
        return suffix switch
        {
            39 => (AssetType.Bdr, "BDR de ETF"),
            > 30 => (AssetType.Bdr, "BDR"),
            _ when said.Type == AssetType.Bdr => (AssetType.Bdr, "BDR"),
            3 => (AssetType.Stock, "ação ordinária"),
            >= 4 and <= 8 => (AssetType.Stock, "ação preferencial"),
            11 => (AssetType.Unit, "unit"),
            1 or 2 or 12 => (AssetType.SubscriptionRight, "direito de subscrição"),
            _ => (AssetType.SubscriptionRight, "recibo de subscrição"),
        };
    }

    /// <summary>Shares outside the exchange, and those whose code the manager did not write.</summary>
    private NamedAsset NameWithoutCode(AssetKey key, Declarations said)
    {
        var kind = said.Type == AssetType.SubscriptionRight ? "direito ou recibo de subscrição" : "ação sem código";
        var text = said.MostCommon(declaration => declaration.DeclaredName);
        var company = companies.FindByCnpj(said.MostCommon(declaration => declaration.IssuerCnpj)) ?? companies.FindByName(text);
        return company is not null
            ? new NamedAsset(key, said.Type, company.Name, Wording.Join(text, kind)) { Issuer = company.Name, Sector = company.Sector }
            : new NamedAsset(key, said.Type, text is null ? "Não identificado" : FreeText.ToName(text), Wording.Join(kind)) { IsIdentified = text is not null };
    }
}
