using Dapper;
using FundPortfolio.Api.Contract;
using FundPortfolio.Api.Shared.Database;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FundPortfolio.Api.Features.ReadPortfolio;

internal static class ReadPortfolioEndpoint
{
    public static void MapReadPortfolio(this IEndpointRouteBuilder routes) =>
        routes.MapGet(PortfolioAddress.Route, HandleAsync)
            .WithSummary("The portfolio of a fund in a month")
            .ProducesValidationProblem();

    private static async Task<Results<Ok<Portfolio>, NotFound>> HandleAsync(
        [AsParameters] PortfolioAddress address, SqlConnectionFactory connections, CancellationToken cancellationToken)
    {
        const string Sql = """
            select FundName, IsReleased, BlockReason, BlockDetail, NetAssetValue, HiddenPercentage, UndetailedPercentage,
                HiddenUntil, Presentation, DisplayUntil, SourceFile, ScriptVersion, ContentHash
            from portfolio.Portfolio
            where Cnpj = @Cnpj and ReferenceDate = @ReferenceDate;

            select HoldingKind, AssetType, AssetCode, Isin, AssetName, AssetDescription, Issuer, Sector, MaturityDate, Country,
                HeldFundCnpj, Quantity, MarketValue, Weight
            from portfolio.Holding
            where Cnpj = @Cnpj and ReferenceDate = @ReferenceDate
            order by SortOrder;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var results = await connection.QueryMultipleAsync(
            new CommandDefinition(Sql, new { Cnpj = Parameters.Cnpj(address.Cnpj), address.ReferenceDate }, cancellationToken: cancellationToken));
        var portfolio = await results.ReadSingleOrDefaultAsync<Portfolio>();
        return portfolio is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(portfolio with { Holdings = (await results.ReadAsync<Holding>()).AsList() });
    }
}
