using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.MatchIssuers;

/// <summary>What one file of CVM says about public companies. Each kind of file fills a part.</summary>
internal sealed record CompanyFile
{
    public IReadOnlyList<Company> Companies { get; init; } = [];

    /// <summary>The first four letters of the codes that each company declares as its own.</summary>
    public IReadOnlyList<(string IssuerCode, Cnpj Cnpj)> Codes { get; init; } = [];

    public IReadOnlyList<IssuedSecurity> Securities { get; init; } = [];
}
