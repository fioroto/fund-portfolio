using Dapper;
using FundPortfolio.Ingestion.Shared.Database;
using FundPortfolio.Ingestion.Shared.SourceFiles;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Ingestion.Features.MatchIssuers;

internal sealed class MatchIssuersStore(SqlConnectionFactory connections)
{
    private const int MaxNameLength = 150;
    private const int MaxSectorLength = 100;

    private static readonly BulkTable<Issuer> IssuerTable = new BulkTable<Issuer>("#Issuer")
        .Column("IssuerCode", issuer => issuer.IssuerCode)
        .Column("Cnpj", issuer => issuer.Company.Cnpj)
        .Column("TradeName", issuer => Truncate(issuer.Company.TradeName, MaxNameLength))
        .Column("LegalName", issuer => Truncate(issuer.Company.LegalName, MaxNameLength))
        .Column("Sector", issuer => Truncate(issuer.Company.Sector, MaxSectorLength))
        .Column("MatchSource", issuer => issuer.MatchSource);

    /// <summary>The debentures and shares that the funds declared in all the stored months.</summary>
    public async Task<HeldSecurities> ReadHeldSecuritiesAsync(CancellationToken cancellationToken)
    {
        const string Sql = """
            select Code, IssueDate, MaturityDate
            from (
                select AssetCode as Code, StartDate as IssueDate, MaturityDate,
                    row_number() over (
                        partition by AssetCode
                        order by iif(StartDate is null or MaturityDate is null, 1, 0), sum(FundCount) desc, max(ReferenceDate) desc, StartDate, MaturityDate) as Preference
                from portfolio.DeclaredAsset
                where AssetType = 'Debenture' and len(AssetCode) = 6
                group by AssetCode, StartDate, MaturityDate
            ) as terms
            where Preference = 1;

            -- Some ETFs say that a share they lent is a subscription receipt. The code tells it from the real ones.
            select left(AssetCode, 4) as IssuerCode, IssuerCnpj, sum(FundCount) as FundCount
            from portfolio.DeclaredAsset
            where AssetType in ('Stock', 'Unit', 'SubscriptionRight') and IssuerCnpj is not null
                and (AssetCode like '____[3-8]' or AssetCode like '____11')
            group by left(AssetCode, 4), IssuerCnpj;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var results = await connection.QueryMultipleAsync(new CommandDefinition(Sql, cancellationToken: cancellationToken));
        return new HeldSecurities(
            (await results.ReadAsync<HeldDebenture>()).AsList(),
            (await results.ReadAsync<HeldShare>()).AsList());
    }

    /// <summary>Leaves the table equal to the given issuers and returns how many rows changed.</summary>
    public async Task<int> SaveAsync(IReadOnlyList<Issuer> issuers, IReadOnlyList<SourceFile> files, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "select top 0 IssuerCode, Cnpj, TradeName, LegalName, Sector, MatchSource into #Issuer from portfolio.Issuer;",
            transaction: transaction,
            cancellationToken: cancellationToken));
        await IssuerTable.WriteAsync(connection, transaction, issuers, cancellationToken);
        const string Sql = """
            merge portfolio.Issuer with (holdlock) as target
            using #Issuer as source on source.IssuerCode = target.IssuerCode
            when matched and exists (
                -- Without the binary comparison, a name that only changes its capital letters would never change here.
                select source.Cnpj, source.TradeName collate Latin1_General_100_BIN2, source.LegalName collate Latin1_General_100_BIN2,
                    source.Sector collate Latin1_General_100_BIN2, source.MatchSource
                except
                select target.Cnpj, target.TradeName, target.LegalName, target.Sector, target.MatchSource)
                then update set Cnpj = source.Cnpj, TradeName = source.TradeName, LegalName = source.LegalName,
                    Sector = source.Sector, MatchSource = source.MatchSource, UpdatedAt = sysutcdatetime()
            when not matched by target
                then insert (IssuerCode, Cnpj, TradeName, LegalName, Sector, MatchSource)
                values (source.IssuerCode, source.Cnpj, source.TradeName, source.LegalName, source.Sector, source.MatchSource)
            when not matched by source
                then delete;
            """;
        var changed = await connection.ExecuteAsync(new CommandDefinition(Sql, transaction: transaction, cancellationToken: cancellationToken));
        foreach (var file in files.Where(file => file.Status != SourceFileStatus.Imported))
        {
            await SourceFileCatalog.MarkImportedAsync(file, fundListHash: null, connection, transaction, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return changed;
    }

    private static string? Truncate(string? text, int maxLength) => text is null || text.Length <= maxLength ? text : text[..maxLength];
}
