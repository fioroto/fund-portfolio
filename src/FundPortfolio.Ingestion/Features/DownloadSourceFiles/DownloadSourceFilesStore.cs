using Dapper;
using FundPortfolio.Ingestion.Shared.Database;

namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

internal sealed class DownloadSourceFilesStore(SqlConnectionFactory connections)
{
    /// <summary>
    /// The version in use of each file. A rejected version does not count: CVM is asked again until the file is good.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, KnownVersion>> ReadKnownVersionsAsync(CancellationToken cancellationToken)
    {
        const string Sql = """
            select FileName, ContentHash, ETag
            from (
                select *, row_number() over (partition by FileName order by DownloadedAt desc, SourceFileId desc) as Recency
                from ingestion.SourceFile
                where Status <> 'Rejected'
            ) as version
            where Recency = 1;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        var versions = await connection.QueryAsync<KnownVersion>(new CommandDefinition(Sql, cancellationToken: cancellationToken));
        return versions.ToDictionary(version => version.FileName, StringComparer.Ordinal);
    }

    /// <summary>The server stamped the same content again: only the stamp changes.</summary>
    public async Task UpdateStampAsync(NewVersion version, CancellationToken cancellationToken)
    {
        const string Sql = """
            update ingestion.SourceFile
            set ETag = @ETag, LastModified = @LastModified
            where FileName = @FileName and ContentHash = @ContentHash;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(Sql, version, cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Makes the version the one to be read next. It may be an old one: CVM can go back to a previous file, and a
    /// rejected file is worth another try, because the program may have changed since.
    /// </summary>
    public async Task SaveAsync(NewVersion version, CancellationToken cancellationToken)
    {
        const string Sql = """
            set xact_abort on;
            begin transaction;
            update ingestion.SourceFile
            set ETag = @ETag, LastModified = @LastModified, Status = 'Downloaded', RejectionReason = null,
                FundListHash = null, DownloadedAt = sysutcdatetime(), ImportedAt = null
            where FileName = @FileName and ContentHash = @ContentHash;
            if @@rowcount = 0
                insert into ingestion.SourceFile (Kind, FileName, Period, ETag, LastModified, ContentHash, SizeInBytes, BlobName, Status)
                values (@Kind, @FileName, @Period, @ETag, @LastModified, @ContentHash, @SizeInBytes, @BlobName, 'Downloaded');
            commit transaction;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(Sql, version, cancellationToken: cancellationToken));
    }
}
