using Dapper;
using FundPortfolio.Ingestion.Shared;
using FundPortfolio.Ingestion.Shared.Database;
using FundPortfolio.Ingestion.Shared.SourceFiles;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

internal sealed class ImportPortfoliosStore(SqlConnectionFactory connections)
{
    private const int MaxFundNameLength = 250;

    private static readonly IdSequence PortfolioIds = new("portfolio.PortfolioId");

    private static readonly BulkTable<NewPortfolio> PortfolioTable = new BulkTable<NewPortfolio>("portfolio.Portfolio")
        .Column("PortfolioId", row => row.PortfolioId)
        .Column("Cnpj", row => row.Portfolio.Fund.Cnpj)
        .Column("ReferenceDate", row => row.Portfolio.ReferenceDate)
        .Column("Version", row => row.Version)
        .Column("SourceFileId", row => row.SourceFileId)
        .Column("FundName", row => Truncate(row.Portfolio.Fund.Name, MaxFundNameLength))
        .Column("IsEtf", row => row.Portfolio.Fund.IsEtf)
        .Column("NetAssetValue", row => row.Portfolio.Fund.NetAssetValue)
        .Column("HiddenPercentage", row => row.Portfolio.HiddenPercentage)
        .Column("GrossHiddenPercentage", row => row.Portfolio.GrossHiddenPercentage)
        .Column("HiddenUntil", row => row.Portfolio.HiddenUntil)
        .Column("UndetailedPercentage", row => row.Portfolio.UndetailedPercentage)
        .Column("Status", row => row.Portfolio.RejectionReason is null ? "Valid" : "Rejected")
        .Column("RejectionReason", row => row.Portfolio.RejectionReason)
        .Column("ContentHash", row => row.ContentHash);

    private static readonly BulkTable<NewHolding> HoldingTable = new BulkTable<NewHolding>("portfolio.Holding")
        .Column("PortfolioId", row => row.PortfolioId)
        .Column("SortOrder", row => row.SortOrder)
        .Column("AssetKey", row => row.Holding.AssetKey)
        .Column("HoldingKind", row => row.Holding.Kind)
        .Column("Quantity", row => row.Holding.Quantity)
        .Column("MarketValue", row => row.Holding.MarketValue)
        .Column("Weight", row => row.Holding.Weight);

    private static readonly BulkTable<NewDeclaredAsset> DeclaredAssetTable = new BulkTable<NewDeclaredAsset>("portfolio.DeclaredAsset")
        .Column("ReferenceDate", row => row.ReferenceDate)
        .Column("LineNumber", row => row.LineNumber)
        .Column("AssetKey", row => row.Asset.AssetKey)
        .Column("AssetType", row => row.Asset.AssetType)
        .Column("SecurityType", row => Truncate(row.Asset.SecurityType, 80))
        .Column("AssetCode", row => Truncate(row.Asset.AssetCode, 60))
        .Column("Isin", row => Truncate(row.Asset.Isin, 12))
        .Column("DeclaredName", row => Truncate(row.Asset.DeclaredName, 250))
        .Column("IssuerCnpj", row => row.Asset.IssuerCnpj)
        .Column("IssuerName", row => Truncate(row.Asset.IssuerName, 150))
        .Column("StartDate", row => row.Asset.StartDate)
        .Column("MaturityDate", row => row.Asset.MaturityDate)
        .Column("IndexCode", row => Truncate(row.Asset.IndexCode, 10))
        .Column("IndexPercentage", row => row.Asset.IndexPercentage)
        .Column("Spread", row => row.Asset.Spread)
        .Column("FixedRate", row => row.Asset.FixedRate)
        .Column("Country", row => Truncate(row.Asset.Country, 60))
        .Column("FundCount", row => row.FundCount);

    public async Task<FundList> ReadFundListAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<(string Cnpj, string? Ticker)>(new CommandDefinition(
            "select Cnpj, max(Ticker) as Ticker from ingestion.vw_FundList group by Cnpj;", cancellationToken: cancellationToken));
        return new FundList(rows
            .Select(row => (Cnpj: Cnpj.ParseOrNull(row.Cnpj), row.Ticker))
            .Where(row => row.Cnpj is not null)
            .ToDictionary(row => row.Cnpj!.Value, row => row.Ticker));
    }

    /// <summary>The net asset value of each fund in its last portfolio before a month, whether it was accepted or not.</summary>
    public async Task<IReadOnlyDictionary<Cnpj, decimal>> ReadLastNetAssetValuesAsync(DateOnly referenceDate, CancellationToken cancellationToken)
    {
        const string Sql = """
            select Cnpj, NetAssetValue
            from (
                select Cnpj, NetAssetValue, row_number() over (partition by Cnpj order by ReferenceDate desc, Version desc) as Recency
                from portfolio.Portfolio
                where ReferenceDate < @referenceDate
            ) as version
            where Recency = 1;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        var portfolios = await connection.QueryAsync<LastPortfolio>(new CommandDefinition(
            Sql, new { referenceDate }, cancellationToken: cancellationToken));
        return portfolios.ToDictionary(portfolio => portfolio.Cnpj, portfolio => portfolio.NetAssetValue);
    }

    /// <summary>
    /// Stores a month in a single transaction: a new version of each portfolio that changed, and what the funds say
    /// about the assets. Returns how many portfolios changed.
    /// </summary>
    public async Task<int> SaveAsync(
        SourceFile file,
        string fundListHash,
        CdaMonth month,
        IReadOnlyCollection<CheckedPortfolio> portfolios,
        CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        var latest = await ReadLatestVersionsAsync(month.ReferenceDate, connection, transaction, cancellationToken);
        var changed = portfolios
            .Select(portfolio => (Portfolio: portfolio, Hash: portfolio.ComputeContentHash(), Latest: latest.GetValueOrDefault(portfolio.Fund.Cnpj)))
            .Where(item => item.Hash != item.Latest?.ContentHash)
            .ToList();
        if (changed.Count > 0)
        {
            var firstId = await PortfolioIds.ReserveAsync(changed.Count, connection, transaction, cancellationToken);
            var rows = changed
                .Select((item, index) => new NewPortfolio(
                    firstId + index, (item.Latest?.Version ?? 0) + 1, file.SourceFileId, item.Hash, item.Portfolio))
                .ToList();
            await PortfolioTable.WriteAsync(connection, transaction, rows, cancellationToken);
            await HoldingTable.WriteAsync(
                connection,
                transaction,
                rows.SelectMany(row => row.Portfolio.Holdings.Select((holding, index) => new NewHolding(row.PortfolioId, index + 1, holding))),
                cancellationToken);
        }

        await connection.ExecuteAsync(new CommandDefinition(
            "delete from portfolio.DeclaredAsset where ReferenceDate = @ReferenceDate;",
            new { month.ReferenceDate },
            transaction,
            cancellationToken: cancellationToken));
        await DeclaredAssetTable.WriteAsync(
            connection,
            transaction,
            month.Assets.Select((item, index) => new NewDeclaredAsset(month.ReferenceDate, index + 1, item.Asset, item.FundCount)),
            cancellationToken);

        await SourceFileCatalog.MarkImportedAsync(file, fundListHash, connection, transaction, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return changed.Count;
    }

    private static async Task<Dictionary<Cnpj, LatestVersion>> ReadLatestVersionsAsync(
        DateOnly referenceDate, SqlConnection connection, SqlTransaction transaction, CancellationToken cancellationToken)
    {
        const string Sql = """
            select Cnpj, Version, ContentHash
            from (
                select Cnpj, Version, ContentHash, row_number() over (partition by Cnpj order by Version desc) as Recency
                from portfolio.Portfolio
                where ReferenceDate = @referenceDate
            ) as version
            where Recency = 1;
            """;
        var versions = await connection.QueryAsync<LatestVersion>(new CommandDefinition(
            Sql, new { referenceDate }, transaction, cancellationToken: cancellationToken));
        return versions.ToDictionary(version => version.Cnpj);
    }

    private static string? Truncate(string? text, int maxLength) => text is null || text.Length <= maxLength ? text : text[..maxLength];

    private sealed record LastPortfolio(Cnpj Cnpj, decimal NetAssetValue);

    private sealed record LatestVersion(Cnpj Cnpj, int Version, string ContentHash);

    private sealed record NewPortfolio(int PortfolioId, int Version, int SourceFileId, string ContentHash, CheckedPortfolio Portfolio);

    private sealed record NewHolding(int PortfolioId, int SortOrder, Holding Holding);

    private sealed record NewDeclaredAsset(DateOnly ReferenceDate, int LineNumber, DeclaredAsset Asset, int FundCount);
}
