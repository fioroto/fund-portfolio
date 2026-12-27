using Dapper;
using FundPortfolio.Ingestion.Shared;
using FundPortfolio.Ingestion.Shared.Database;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Ingestion.Features.NameAssets;

internal sealed class NameAssetsStore(SqlConnectionFactory connections)
{
    private const int MaxNameLength = 250;
    private const int MaxIssuerLength = 150;

    /// <summary>No portfolio declares this line: it takes the place of others when the funds are opened.</summary>
    private static readonly HeldAsset OnlyOnTheScreen = new(AssetKey.NetCash, HasName: false);

    private static readonly BulkTable<NamedAsset> AssetTable = new BulkTable<NamedAsset>("#Asset")
        .Column("AssetKey", asset => asset.AssetKey)
        .Column("AssetType", asset => asset.AssetType)
        .Column("AssetCode", asset => asset.AssetCode)
        .Column("Isin", asset => asset.Isin)
        .Column("AssetName", asset => Truncate(asset.AssetName, MaxNameLength))
        .Column("AssetDescription", asset => Truncate(asset.AssetDescription, MaxNameLength))
        .Column("Issuer", asset => Truncate(asset.Issuer, MaxIssuerLength))
        .Column("Sector", asset => asset.Sector)
        .Column("MaturityDate", asset => asset.MaturityDate)
        .Column("Country", asset => asset.Country)
        .Column("HeldFundCnpj", asset => asset.HeldFundCnpj)
        .Column("IsIdentified", asset => asset.IsIdentified);

    public async Task<NamingInput> ReadAsync(CancellationToken cancellationToken)
    {
        const string Sql = """
            select held.AssetKey, cast(iif(asset.AssetKey is null, 0, 1) as bit) as HasName
            from (select distinct AssetKey from portfolio.Holding) as held
            left join portfolio.Asset as asset on asset.AssetKey = held.AssetKey;

            -- Abroad each lot has a date of its own. The maturity that means something is in the key.
            select AssetKey, AssetType, SecurityType, AssetCode, Isin, DeclaredName, IssuerCnpj, IssuerName, terms.MaturityDate,
                IndexCode, IndexPercentage, Spread, FixedRate, Country, max(ReferenceDate) as LastReferenceDate, sum(FundCount) as FundCount
            from portfolio.DeclaredAsset as asset
            cross apply (select iif(asset.AssetType = 'Foreign', null, asset.MaturityDate) as MaturityDate) as terms
            group by AssetKey, AssetType, SecurityType, AssetCode, Isin, DeclaredName, IssuerCnpj, IssuerName, terms.MaturityDate,
                IndexCode, IndexPercentage, Spread, FixedRate, Country;

            select IssuerCode, Cnpj, TradeName, LegalName, Sector, cast(iif(MatchSource = 'Declared', 1, 0) as bit) as IsDeclared
            from portfolio.Issuer
            order by IssuerCode;

            select coalesce(list.Cnpj, portfolio.Cnpj) as Cnpj, list.Ticker, list.FundName as ListedName, portfolio.FundName as CvmName, portfolio.IsEtf
            from (select Cnpj, max(Ticker) as Ticker, max(FundName) as FundName from ingestion.vw_FundList group by Cnpj) as list
            full join (
                select Cnpj, FundName, IsEtf, row_number() over (partition by Cnpj order by ReferenceDate desc, Version desc) as Position
                from portfolio.Portfolio
            ) as portfolio on portfolio.Cnpj = list.Cnpj
            where coalesce(portfolio.Position, 1) = 1;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var results = await connection.QueryMultipleAsync(new CommandDefinition(Sql, cancellationToken: cancellationToken));
        return new NamingInput(
            [.. await results.ReadAsync<HeldAsset>(), OnlyOnTheScreen],
            (await results.ReadAsync<Declaration>()).AsList(),
            (await results.ReadAsync<CompanyCode>()).AsList(),
            [.. from fund in await results.ReadAsync<(string Cnpj, string? Ticker, string? ListedName, string? CvmName, bool? IsEtf)>()
                let cnpj = Cnpj.ParseOrNull(fund.Cnpj)
                where cnpj is not null // The list belongs to another team, and may have lines that are not a fund yet.
                select new KnownFund(cnpj.Value, fund.Ticker, fund.ListedName, fund.CvmName, fund.IsEtf)])
        {
            NumberedAssets = await ReadNumberedAssetsAsync(cancellationToken),
        };
    }

    /// <summary>Writes what is new or different and returns how many rows changed.</summary>
    public async Task<int> SaveAsync(IReadOnlyList<NamedAsset> assets, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            select top 0 AssetKey, AssetType, AssetCode, Isin, AssetName, AssetDescription, Issuer, Sector, MaturityDate, Country, HeldFundCnpj, IsIdentified
            into #Asset
            from portfolio.Asset;
            """,
            transaction: transaction,
            cancellationToken: cancellationToken));
        await AssetTable.WriteAsync(connection, transaction, assets, cancellationToken);
        const string Sql = """
            merge portfolio.Asset with (holdlock) as target
            using #Asset as source on source.AssetKey = target.AssetKey
            when matched and exists (
                -- Without the binary comparison, a name that only changes its capital letters would never change here.
                select source.AssetType, source.AssetCode, source.Isin, source.AssetName collate Latin1_General_100_BIN2,
                    source.AssetDescription collate Latin1_General_100_BIN2, source.Issuer collate Latin1_General_100_BIN2,
                    source.Sector collate Latin1_General_100_BIN2, source.MaturityDate, source.Country collate Latin1_General_100_BIN2, source.HeldFundCnpj,
                    source.IsIdentified
                except
                select target.AssetType, target.AssetCode, target.Isin, target.AssetName, target.AssetDescription, target.Issuer,
                    target.Sector, target.MaturityDate, target.Country, target.HeldFundCnpj, target.IsIdentified)
                then update set AssetType = source.AssetType, AssetCode = source.AssetCode, Isin = source.Isin, AssetName = source.AssetName,
                    AssetDescription = source.AssetDescription, Issuer = source.Issuer, Sector = source.Sector, MaturityDate = source.MaturityDate,
                    Country = source.Country, HeldFundCnpj = source.HeldFundCnpj, IsIdentified = source.IsIdentified, UpdatedAt = sysutcdatetime()
            when not matched by target
                then insert (AssetKey, AssetType, AssetCode, Isin, AssetName, AssetDescription, Issuer, Sector, MaturityDate, Country, HeldFundCnpj,
                    IsIdentified)
                values (source.AssetKey, source.AssetType, source.AssetCode, source.Isin, source.AssetName, source.AssetDescription, source.Issuer,
                    source.Sector, source.MaturityDate, source.Country, source.HeldFundCnpj, source.IsIdentified);
            """;
        var changed = await connection.ExecuteAsync(new CommandDefinition(Sql, transaction: transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
        return changed;
    }

    /// <summary>
    /// A fund declares what it has abroad by ticker and, in the place of the name, by the number that the administrator
    /// gives to it. Months later, only by the number. The fund must have held that ticker itself, because another one may
    /// use the number for something else. A short number, such as 82, stands for many assets.
    /// </summary>
    private async Task<IReadOnlyList<NumberedAsset>> ReadNumberedAssetsAsync(CancellationToken cancellationToken)
    {
        const string Sql = """
            select distinct AssetKey, TickerKey
            from (
                select numbered.AssetKey, known.AssetKey as TickerKey,
                    rank() over (partition by numbered.Cnpj, numbered.AssetKey order by earlier.ReferenceDate desc) as Position
                from (
                    select portfolio.Cnpj, holding.AssetKey, min(portfolio.ReferenceDate) as FirstReferenceDate
                    from portfolio.Holding as holding
                    join portfolio.Portfolio as portfolio on portfolio.PortfolioId = holding.PortfolioId
                    where holding.AssetKey like 'FOREIGN|[0-9][0-9][0-9][0-9][0-9]%|%'
                    group by portfolio.Cnpj, holding.AssetKey
                ) as numbered
                join portfolio.Portfolio as earlier on earlier.Cnpj = numbered.Cnpj and earlier.ReferenceDate < numbered.FirstReferenceDate
                join portfolio.Holding as known on known.PortfolioId = earlier.PortfolioId
                join portfolio.DeclaredAsset as declared on declared.ReferenceDate = earlier.ReferenceDate and declared.AssetKey = known.AssetKey
                where declared.AssetType = 'Foreign' and declared.AssetCode is not null and declared.DeclaredName not like '%[^0-9]%'
                    and numbered.AssetKey like 'FOREIGN|' + declared.DeclaredName collate Latin1_General_100_BIN2 + '|%'
            ) as candidate
            where Position = 1;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<NumberedAsset>(new CommandDefinition(Sql, cancellationToken: cancellationToken))).AsList();
    }

    private static string? Truncate(string? text, int maxLength) => text is null || text.Length <= maxLength ? text : text[..maxLength];
}
