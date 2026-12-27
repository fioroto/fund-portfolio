using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.MatchIssuers;

/// <summary>What the funds say about the securities whose issuer has to be found.</summary>
internal sealed record HeldSecurities(IReadOnlyList<HeldDebenture> Debentures, IReadOnlyList<HeldShare> Shares);

/// <summary>A debenture in the portfolio of any fund, with the dates that most of them declare.</summary>
internal sealed record HeldDebenture(string Code, DateOnly? IssueDate, DateOnly? MaturityDate);

/// <summary>The company that some funds write next to a share.</summary>
/// <param name="IssuerCode">The first four letters of the code.</param>
/// <param name="IssuerCnpj">The company, according to the fund.</param>
/// <param name="FundCount">How many funds say so.</param>
internal sealed record HeldShare(string IssuerCode, Cnpj IssuerCnpj, int FundCount);
