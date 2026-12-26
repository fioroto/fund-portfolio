using Dapper;
using FundPortfolio.Ingestion.Shared.Database;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Ingestion.Features.PublishPortfolios;

internal sealed class PublishPortfoliosStore(SqlConnectionFactory connections)
{
    private static readonly BulkTable<Publication> PublicationTable = new BulkTable<Publication>("#Publication")
        .Column("Cnpj", publication => publication.Cnpj)
        .Column("ReferenceDate", publication => publication.ReferenceDate)
        .Column("PortfolioId", publication => publication.PortfolioId)
        .Column("LookThroughPortfolioId", publication => publication.LookThroughPortfolioId)
        .Column("IsCurrent", publication => publication.IsCurrent)
        .Column("DisplayUntil", publication => publication.DisplayUntil);

    public async Task<IReadOnlyList<Candidate>> ReadCandidatesAsync(CancellationToken cancellationToken)
    {
        const string Sql = """
            select portfolio.Cnpj, portfolio.IsEtf, portfolio.ReferenceDate, portfolio.Version, portfolio.PortfolioId,
                lookThrough.LookThroughPortfolioId, lookThrough.UnavailablePercentage,
                cast(iif(nameless.LookThroughPortfolioId is null and namelessDeclared.PortfolioId is null, 1, 0) as bit) as HasAllNames
            from portfolio.LookThroughPortfolio as lookThrough
            join portfolio.Portfolio as portfolio on portfolio.PortfolioId = lookThrough.PortfolioId
            left join (
                select distinct holding.LookThroughPortfolioId
                from portfolio.LookThroughHolding as holding
                where not exists (select 1 from portfolio.Asset as asset where asset.AssetKey = holding.AssetKey)
            ) as nameless on nameless.LookThroughPortfolioId = lookThrough.LookThroughPortfolioId
            left join (
                select distinct holding.PortfolioId
                from portfolio.Holding as holding
                where not exists (select 1 from portfolio.Asset as asset where asset.AssetKey = holding.AssetKey)
            ) as namelessDeclared on namelessDeclared.PortfolioId = lookThrough.PortfolioId
            where portfolio.Status = 'Valid';
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<Candidate>(new CommandDefinition(Sql, cancellationToken: cancellationToken))).AsList();
    }

    /// <summary>Changes what the API shows, all at once, and returns how many fund-months changed.</summary>
    public async Task<int> SaveAsync(IReadOnlyList<Publication> publications, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "select top 0 Cnpj, ReferenceDate, PortfolioId, LookThroughPortfolioId, IsCurrent, DisplayUntil into #Publication from portfolio.Publication;",
            transaction: transaction,
            cancellationToken: cancellationToken));
        await PublicationTable.WriteAsync(connection, transaction, publications, cancellationToken);
        const string Sql = """
            set nocount on;
            declare @changed int;

            -- Versions are never deleted, so a month only leaves when the configuration becomes stricter.
            delete target
            from portfolio.Publication as target
            where not exists (
                select 1 from #Publication as source where source.Cnpj = target.Cnpj and source.ReferenceDate = target.ReferenceDate
            );
            set @changed = @@rowcount;

            -- A fund has a single current month: the old one leaves before the new one enters.
            update target
            set IsCurrent = 0
            from portfolio.Publication as target
            join #Publication as source on source.Cnpj = target.Cnpj and source.ReferenceDate = target.ReferenceDate
            where target.IsCurrent = 1 and source.IsCurrent = 0;

            update target
            set PortfolioId = source.PortfolioId,
                LookThroughPortfolioId = source.LookThroughPortfolioId,
                IsCurrent = source.IsCurrent,
                DisplayUntil = source.DisplayUntil,
                PublishedAt = iif(target.LookThroughPortfolioId = source.LookThroughPortfolioId, target.PublishedAt, sysutcdatetime())
            from portfolio.Publication as target
            join #Publication as source on source.Cnpj = target.Cnpj and source.ReferenceDate = target.ReferenceDate
            where target.LookThroughPortfolioId <> source.LookThroughPortfolioId
                or target.IsCurrent <> source.IsCurrent
                or target.DisplayUntil <> source.DisplayUntil;
            set @changed += @@rowcount;

            insert into portfolio.Publication (Cnpj, ReferenceDate, PortfolioId, LookThroughPortfolioId, IsCurrent, DisplayUntil)
            select source.Cnpj, source.ReferenceDate, source.PortfolioId, source.LookThroughPortfolioId, source.IsCurrent, source.DisplayUntil
            from #Publication as source
            where not exists (
                select 1 from portfolio.Publication as target where target.Cnpj = source.Cnpj and target.ReferenceDate = source.ReferenceDate
            );
            set @changed += @@rowcount;

            select @changed;
            """;
        var changed = await connection.ExecuteScalarAsync<int>(new CommandDefinition(Sql, transaction: transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
        return changed;
    }
}
