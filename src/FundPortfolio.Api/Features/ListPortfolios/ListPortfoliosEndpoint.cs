using Dapper;
using FundPortfolio.Api.Shared.Database;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FundPortfolio.Api.Features.ListPortfolios;

/// <summary>Which portfolios are registered: enough for who registers to find out what changed.</summary>
internal static class ListPortfoliosEndpoint
{
    public static void MapListPortfolios(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/portfolios", HandleAsync).WithSummary("Which portfolios are registered");

    private static async Task<Ok<IEnumerable<RegisteredPortfolio>>> HandleAsync(SqlConnectionFactory connections, CancellationToken cancellationToken)
    {
        const string Sql = """
            select Cnpj, ReferenceDate, ContentHash, UpdatedAt at time zone 'UTC' as UpdatedAt
            from portfolio.Portfolio
            order by Cnpj, ReferenceDate;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        return TypedResults.Ok(await connection.QueryAsync<RegisteredPortfolio>(new CommandDefinition(Sql, cancellationToken: cancellationToken)));
    }

    internal sealed record RegisteredPortfolio
    {
        public required string Cnpj { get; init; }

        public required DateOnly ReferenceDate { get; init; }

        public required string ContentHash { get; init; }

        public required DateTimeOffset UpdatedAt { get; init; }
    }
}
