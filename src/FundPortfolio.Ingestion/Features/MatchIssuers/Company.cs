using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.MatchIssuers;

/// <summary>A company that is or was registered at CVM.</summary>
internal sealed record Company(Cnpj Cnpj, string? LegalName, string? TradeName = null, string? Sector = null)
{
    /// <summary>The same company with what a newer file says about it.</summary>
    public Company Update(Company newer) => this with
    {
        LegalName = newer.LegalName ?? LegalName,
        TradeName = newer.TradeName ?? TradeName,
        Sector = newer.Sector ?? Sector,
    };
}
