using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>A line after the reading rules: which asset it is, and its value with the sign that enters the sum.</summary>
/// <param name="Asset">What was bought, sold, lent or borrowed.</param>
/// <param name="Application">The group under which the manager filed the position.</param>
/// <param name="Value">Market value, negative when it subtracts from the portfolio.</param>
/// <param name="Quantity">Null when it is not informed or makes no sense, as in cash.</param>
internal sealed record Position(IdentifiedAsset Asset, Application Application, decimal Value, decimal? Quantity)
{
    /// <summary>
    /// The company behind a share, when the price can tell which one it is. A warrant that costs almost nothing to
    /// exercise has the price of the share, so it has no issuer here.
    /// </summary>
    public Cnpj? Issuer { get; init; }
}
