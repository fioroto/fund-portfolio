using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Api.Contract;

/// <summary>Which portfolio a request is about. The descriptions go to the document of the API, which ignores comments here.</summary>
public sealed record PortfolioAddress
{
    public const string Route = "/funds/{cnpj}/portfolios/{referenceDate}";

    [Description("CNPJ without punctuation.")]
    [RegularExpression(Portfolio.CnpjPattern)]
    public required string Cnpj { get; init; }

    [Description("The last day of the month, such as 2026-11-30.")]
    [LastDayOfMonth]
    public required DateOnly ReferenceDate { get; init; }
}
