using Dapper;
using FundPortfolio.Api.Shared.Database;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FundPortfolio.Api.Features.ListFunds;

/// <summary>The funds whose portfolios are captured. The table belongs to another system: this API only reads it.</summary>
internal static class ListFundsEndpoint
{
    public static void MapListFunds(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/funds", HandleAsync).WithSummary("The funds whose portfolios are captured");

    private static async Task<Ok<IEnumerable<ListedFund>>> HandleAsync(SqlConnectionFactory connections, CancellationToken cancellationToken)
    {
        const string Sql = "select Cnpj, Ticker, FundName as Name from portfolio.vw_FundList order by Cnpj, Ticker;";
        await using var connection = await connections.OpenAsync(cancellationToken);
        return TypedResults.Ok(await connection.QueryAsync<ListedFund>(new CommandDefinition(Sql, cancellationToken: cancellationToken)));
    }

    internal sealed record ListedFund(string Cnpj, string? Ticker, string? Name);
}
