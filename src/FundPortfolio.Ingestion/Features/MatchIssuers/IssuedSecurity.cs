using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.MatchIssuers;

/// <summary>A debenture or other security that a company describes in its reference form.</summary>
/// <param name="Cnpj">The company.</param>
/// <param name="Codes">Every text of the description that looks like the code of a debenture.</param>
/// <param name="IssueDate">Day of the issue.</param>
/// <param name="MaturityDate">Day of the maturity.</param>
/// <param name="IssueDigits">
/// Last digit of the number of the issue, which is also the last digit of the code: RENTA5 is of the 5th, 15th or
/// 25th issue. Empty when the security is not a debenture.
/// </param>
internal sealed record IssuedSecurity(
    Cnpj Cnpj, IReadOnlyList<string> Codes, DateOnly? IssueDate, DateOnly? MaturityDate, IReadOnlyList<int> IssueDigits);
