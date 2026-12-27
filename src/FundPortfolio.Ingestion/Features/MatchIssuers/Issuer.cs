namespace FundPortfolio.Ingestion.Features.MatchIssuers;

/// <summary>The company behind the first four letters of a code.</summary>
internal sealed record Issuer(string IssuerCode, Company Company, MatchSource MatchSource);

internal enum MatchSource
{
    /// <summary>The company told CVM that the code is its own, or the funds name it as the issuer.</summary>
    Declared,

    /// <summary>Deduced from the terms of a debenture.</summary>
    Matched,
}
