using Dapper;
using FundPortfolio.Api.Contract;
using FundPortfolio.Api.Shared.Database;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Api.Features.SavePortfolio;

/// <summary>
/// Stores the portfolio of a fund in a month as it comes, in the place of the one that was there. It all enters in a
/// single transaction, so a failure halfway leaves the one that was there, and sending the same one again does no harm.
/// </summary>
internal static class SavePortfolioEndpoint
{
    private static readonly BulkTable<HoldingRow> HoldingTable = new BulkTable<HoldingRow>("portfolio.Holding")
        .Column("Cnpj", row => row.Address.Cnpj)
        .Column("ReferenceDate", row => row.Address.ReferenceDate)
        .Column("SortOrder", row => row.SortOrder)
        .Column("HoldingKind", row => row.Holding.HoldingKind)
        .Column("AssetType", row => row.Holding.AssetType)
        .Column("AssetCode", row => row.Holding.AssetCode)
        .Column("Isin", row => row.Holding.Isin)
        .Column("AssetName", row => row.Holding.AssetName)
        .Column("AssetDescription", row => row.Holding.AssetDescription)
        .Column("Issuer", row => row.Holding.Issuer)
        .Column("Sector", row => row.Holding.Sector)
        .Column("MaturityDate", row => row.Holding.MaturityDate)
        .Column("Country", row => row.Holding.Country)
        .Column("HeldFundCnpj", row => row.Holding.HeldFundCnpj)
        .Column("Quantity", row => row.Holding.Quantity)
        .Column("MarketValue", row => row.Holding.MarketValue)
        .Column("Weight", row => row.Holding.Weight);

    public static void MapSavePortfolio(this IEndpointRouteBuilder routes) =>
        routes.MapPut(PortfolioAddress.Route, HandleAsync)
            .WithSummary("Creates or replaces the portfolio of a fund in a month")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<Created, NoContent>> HandleAsync(
        [AsParameters] PortfolioAddress address, Portfolio portfolio, SqlConnectionFactory connections, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        var isNew = await SaveHeaderAsync(address, portfolio, connection, transaction, cancellationToken);
        var rows = portfolio.Holdings.Select((holding, index) => new HoldingRow(address, index + 1, holding));
        await HoldingTable.WriteAsync(connection, transaction, rows, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return isNew ? TypedResults.Created() : TypedResults.NoContent();
    }

    /// <summary>Also removes the assets that were there. Returns whether the portfolio is new.</summary>
    private static Task<bool> SaveHeaderAsync(
        PortfolioAddress address, Portfolio portfolio, SqlConnection connection, SqlTransaction transaction, CancellationToken cancellationToken)
    {
        // The hints keep two requests for the same month from both finding nothing to update.
        const string Sql = """
            set nocount on;
            declare @isNew bit = 0;

            update portfolio.Portfolio with (updlock, serializable)
            set FundName = @FundName,
                IsReleased = @IsReleased,
                BlockReason = @BlockReason,
                BlockDetail = @BlockDetail,
                NetAssetValue = @NetAssetValue,
                HiddenPercentage = @HiddenPercentage,
                UndetailedPercentage = @UndetailedPercentage,
                HiddenUntil = @HiddenUntil,
                Presentation = @Presentation,
                DisplayUntil = @DisplayUntil,
                SourceFile = @SourceFile,
                ScriptVersion = @ScriptVersion,
                ContentHash = @ContentHash
            where Cnpj = @Cnpj and ReferenceDate = @ReferenceDate;

            if @@rowcount = 0
            begin
                insert into portfolio.Portfolio
                    (Cnpj, ReferenceDate, FundName, IsReleased, BlockReason, BlockDetail, NetAssetValue, HiddenPercentage,
                    UndetailedPercentage, HiddenUntil, Presentation, DisplayUntil, SourceFile, ScriptVersion, ContentHash)
                values
                    (@Cnpj, @ReferenceDate, @FundName, @IsReleased, @BlockReason, @BlockDetail, @NetAssetValue, @HiddenPercentage,
                    @UndetailedPercentage, @HiddenUntil, @Presentation, @DisplayUntil, @SourceFile, @ScriptVersion, @ContentHash);
                set @isNew = 1;
            end;

            delete from portfolio.Holding where Cnpj = @Cnpj and ReferenceDate = @ReferenceDate;
            select @isNew;
            """;
        var parameters = new
        {
            Cnpj = Parameters.Cnpj(address.Cnpj),
            address.ReferenceDate,
            portfolio.FundName,
            portfolio.IsReleased,
            BlockReason = portfolio.BlockReason?.ToString(),
            portfolio.BlockDetail,
            portfolio.NetAssetValue,
            portfolio.HiddenPercentage,
            portfolio.UndetailedPercentage,
            portfolio.HiddenUntil,
            Presentation = portfolio.Presentation?.ToString(),
            portfolio.DisplayUntil,
            portfolio.SourceFile,
            portfolio.ScriptVersion,
            portfolio.ContentHash,
        };
        return connection.ExecuteScalarAsync<bool>(new CommandDefinition(Sql, parameters, transaction, cancellationToken: cancellationToken));
    }

    private sealed record HoldingRow(PortfolioAddress Address, int SortOrder, Holding Holding);
}
