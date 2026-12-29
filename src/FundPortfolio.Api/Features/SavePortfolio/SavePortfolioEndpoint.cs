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
    private static readonly BulkTable<HoldingRow> NewHoldings = new BulkTable<HoldingRow>("#NewHolding")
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

    // The hints of the update keep two requests for the same month from both finding nothing to update.
    // The one of the last insert makes SQL Server look only for this portfolio when it checks the foreign key. With many assets,
    // it would rather read the whole table and wait for the portfolios that other requests are changing. Those requests would do
    // the same, and each would wait for the other.
    private static readonly string ReplaceSql = $"""
        set nocount, xact_abort on;
        declare @isNew bit = 0;
        begin transaction;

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

        insert into portfolio.Holding (Cnpj, ReferenceDate, {NewHoldings.ColumnNames})
        select @Cnpj, @ReferenceDate, {NewHoldings.ColumnNames}
        from #NewHolding
        option (loop join);

        commit transaction;
        select @isNew;
        """;

    public static void MapSavePortfolio(this IEndpointRouteBuilder routes) =>
        routes.MapPut(PortfolioAddress.Route, HandleAsync)
            .WithSummary("Creates or replaces the portfolio of a fund in a month")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<Created, NoContent>> HandleAsync(
        [AsParameters] PortfolioAddress address, Portfolio portfolio, SqlConnectionFactory connections, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await BringHoldingsAsync(portfolio.Holdings, connection, cancellationToken);
        var isNew = await ReplaceAsync(address, portfolio, connection, cancellationToken);
        return isNew ? TypedResults.Created() : TypedResults.NoContent();
    }

    /// <summary>The assets travel before the transaction begins, so that it holds the tables only while it changes them.</summary>
    private static async Task BringHoldingsAsync(IReadOnlyList<Holding> holdings, SqlConnection connection, CancellationToken cancellationToken)
    {
        // It lasts until the connection goes back to the pool. With parameters, it would only last until the end of the command.
        var sql = $"select top (0) {NewHoldings.ColumnNames} into #NewHolding from portfolio.Holding;";
        await connection.ExecuteAsync(new CommandDefinition(sql, cancellationToken: cancellationToken));
        await NewHoldings.WriteAsync(connection, holdings.Select((holding, index) => new HoldingRow(index + 1, holding)), cancellationToken);
    }

    /// <summary>Returns whether the portfolio is new.</summary>
    private static Task<bool> ReplaceAsync(PortfolioAddress address, Portfolio portfolio, SqlConnection connection, CancellationToken cancellationToken)
    {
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
        return connection.ExecuteScalarAsync<bool>(new CommandDefinition(ReplaceSql, parameters, cancellationToken: cancellationToken));
    }

    private sealed record HoldingRow(int SortOrder, Holding Holding);
}
