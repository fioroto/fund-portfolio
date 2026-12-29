using Dapper;
using FundPortfolio.Api.Contract;
using FundPortfolio.Api.Shared.Database;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FundPortfolio.Api.Features.DeletePortfolio;

internal static class DeletePortfolioEndpoint
{
    public static void MapDeletePortfolio(this IEndpointRouteBuilder routes) =>
        routes.MapDelete(PortfolioAddress.Route, HandleAsync)
            .WithSummary("Removes the portfolio of a fund in a month")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<NoContent, NotFound>> HandleAsync(
        [AsParameters] PortfolioAddress address, SqlConnectionFactory connections, CancellationToken cancellationToken)
    {
        // The portfolio is locked before its assets, as who saves does. In the opposite order, each could wait for the other.
        const string Sql = """
            set nocount, xact_abort on;
            begin transaction;
            declare @found int = (
                select count(*)
                from portfolio.Portfolio with (updlock, serializable)
                where Cnpj = @Cnpj and ReferenceDate = @ReferenceDate);
            delete from portfolio.Holding where Cnpj = @Cnpj and ReferenceDate = @ReferenceDate;
            delete from portfolio.Portfolio where Cnpj = @Cnpj and ReferenceDate = @ReferenceDate;
            commit transaction;
            select @found;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        var found = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(Sql, new { Cnpj = Parameters.Cnpj(address.Cnpj), address.ReferenceDate }, cancellationToken: cancellationToken));
        return found > 0 ? TypedResults.NoContent() : TypedResults.NotFound();
    }
}
