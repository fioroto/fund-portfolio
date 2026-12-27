using Dapper;
using FundPortfolio.Ingestion.Shared.Database;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

internal sealed class ExpandPortfoliosStore(SqlConnectionFactory connections)
{
    private static readonly IdSequence LookThroughPortfolioIds = new("portfolio.LookThroughPortfolioId");

    private static readonly BulkTable<NewPortfolio> PortfolioTable = new BulkTable<NewPortfolio>("portfolio.LookThroughPortfolio")
        .Column("LookThroughPortfolioId", row => row.LookThroughPortfolioId)
        .Column("PortfolioId", row => row.Portfolio.PortfolioId)
        .Column("HoldingCount", row => row.Portfolio.Holdings.Count)
        .Column("HiddenPercentage", row => row.Portfolio.HiddenPercentage)
        .Column("HiddenUntil", row => row.Portfolio.HiddenUntil)
        .Column("UndetailedPercentage", row => row.Portfolio.UndetailedPercentage)
        .Column("UnavailablePercentage", row => row.Portfolio.UnavailablePercentage)
        .Column("Presentation", row => row.Portfolio.Presentation)
        .Column("ContentHash", row => row.ContentHash);

    private static readonly BulkTable<NewHolding> HoldingTable = new BulkTable<NewHolding>("portfolio.LookThroughHolding")
        .Column("LookThroughPortfolioId", row => row.LookThroughPortfolioId)
        .Column("SortOrder", row => row.SortOrder)
        .Column("AssetKey", row => row.Holding.AssetKey)
        .Column("HoldingKind", row => row.Holding.Kind)
        .Column("Quantity", row => row.Holding.Quantity)
        .Column("MarketValue", row => row.Holding.MarketValue)
        .Column("Weight", row => row.Holding.Weight);

    public async Task<IReadOnlyList<DateOnly>> GetMonthsAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var months = await connection.QueryAsync<DateOnly>(new CommandDefinition(
            "select distinct ReferenceDate from portfolio.Portfolio order by ReferenceDate;", cancellationToken: cancellationToken));
        return months.AsList();
    }

    /// <summary>Takes the newest version of each fund, and leaves out the fund whose newest version was rejected.</summary>
    public async Task<StoredMonth> ReadAsync(DateOnly referenceDate, CancellationToken cancellationToken)
    {
        const string Sql = """
            select PortfolioId, Cnpj, IsEtf, NetAssetValue, HiddenPercentage, GrossHiddenPercentage, HiddenUntil
            into #Portfolio
            from (
                select *, row_number() over (partition by Cnpj order by Version desc) as Recency
                from portfolio.Portfolio
                where ReferenceDate = @referenceDate
            ) as version
            where Recency = 1 and Status = 'Valid';

            select PortfolioId, AssetKey, HoldingKind, Quantity, MarketValue
            from portfolio.Holding
            where PortfolioId in (select PortfolioId from #Portfolio)
            order by PortfolioId, SortOrder;

            select
                PortfolioId, Cnpj, IsEtf,
                cast(iif(Cnpj in (select Cnpj from ingestion.vw_FundList), 1, 0) as bit) as IsListed,
                NetAssetValue, HiddenPercentage, GrossHiddenPercentage, HiddenUntil
            from #Portfolio
            order by Cnpj;

            select Cnpj from portfolio.Portfolio where ReferenceDate = eomonth(@referenceDate, -1) and IsEtf = 0
            intersect
            select Cnpj from portfolio.Portfolio where ReferenceDate = eomonth(@referenceDate, -2)
            except
            select Cnpj from portfolio.Portfolio where ReferenceDate = @referenceDate;

            select AssetKey from portfolio.Asset where IsIdentified = 0;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var results = await connection.QueryMultipleAsync(new CommandDefinition(Sql, new { referenceDate }, cancellationToken: cancellationToken));
        var holdings = (await results.ReadAsync<StoredHolding>()).ToLookup(holding => holding.PortfolioId);
        var portfolios = await results.ReadAsync<StoredPortfolio>();
        return new StoredMonth(
            portfolios.ToDictionary(portfolio => portfolio.Cnpj, portfolio => portfolio with { Holdings = [.. holdings[portfolio.PortfolioId]] }),
            (await results.ReadAsync<Shared.Cnpj>()).ToHashSet(),
            (await results.ReadAsync<Shared.AssetKey>()).ToHashSet());
    }

    /// <summary>Stores the portfolios that are not equal to the last ones stored and returns how many they were.</summary>
    public async Task<int> SaveAsync(DateOnly referenceDate, IReadOnlyCollection<LookThroughPortfolio> portfolios, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        var storedHashes = await ReadHashesAsync(referenceDate, connection, transaction, cancellationToken);
        var changed = portfolios
            .Select(portfolio => (Portfolio: portfolio, Hash: portfolio.ComputeContentHash()))
            .Where(item => item.Hash != storedHashes.GetValueOrDefault(item.Portfolio.PortfolioId))
            .ToList();
        if (changed.Count == 0)
        {
            return 0;
        }

        var firstId = await LookThroughPortfolioIds.ReserveAsync(changed.Count, connection, transaction, cancellationToken);
        var rows = changed.Select((item, index) => new NewPortfolio(firstId + index, item.Hash, item.Portfolio)).ToList();
        await PortfolioTable.WriteAsync(connection, transaction, rows, cancellationToken);
        await HoldingTable.WriteAsync(
            connection,
            transaction,
            rows.SelectMany(row => row.Portfolio.Holdings.Select((holding, index) => new NewHolding(row.LookThroughPortfolioId, index + 1, holding))),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return changed.Count;
    }

    private static async Task<Dictionary<int, string>> ReadHashesAsync(
        DateOnly referenceDate, SqlConnection connection, SqlTransaction transaction, CancellationToken cancellationToken)
    {
        const string Sql = """
            select PortfolioId, ContentHash
            from (
                select lookThrough.PortfolioId, lookThrough.ContentHash,
                    row_number() over (partition by lookThrough.PortfolioId order by lookThrough.LookThroughPortfolioId desc) as Recency
                from portfolio.LookThroughPortfolio as lookThrough
                join portfolio.Portfolio as portfolio on portfolio.PortfolioId = lookThrough.PortfolioId
                where portfolio.ReferenceDate = @referenceDate
            ) as version
            where Recency = 1;
            """;
        var hashes = await connection.QueryAsync<(int PortfolioId, string ContentHash)>(new CommandDefinition(
            Sql, new { referenceDate }, transaction, cancellationToken: cancellationToken));
        return hashes.ToDictionary(row => row.PortfolioId, row => row.ContentHash);
    }

    private sealed record NewPortfolio(int LookThroughPortfolioId, string ContentHash, LookThroughPortfolio Portfolio);

    private sealed record NewHolding(int LookThroughPortfolioId, int SortOrder, LookThroughHolding Holding);
}
