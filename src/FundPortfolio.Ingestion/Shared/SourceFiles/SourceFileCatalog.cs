using Dapper;
using FundPortfolio.Ingestion.Shared.Database;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Ingestion.Shared.SourceFiles;

/// <summary>Finds the files that a slice has to read and records whether they were accepted.</summary>
internal sealed class SourceFileCatalog(SqlConnectionFactory connections, SourceFileStorage storage)
{
    private const int MaxReasonLength = 400;

    /// <summary>The newest version of each file of a kind, skipping the rejected ones, oldest period first.</summary>
    public async Task<IReadOnlyList<SourceFile>> GetLatestAsync(SourceFileKind kind, CancellationToken cancellationToken)
    {
        const string Sql = """
            select SourceFileId, Kind, FileName, Period, BlobName, Status, FundListHash
            from (
                select *, row_number() over (partition by FileName order by DownloadedAt desc, SourceFileId desc) as Recency
                from ingestion.SourceFile
                where Kind = @Kind and Status <> 'Rejected'
            ) as version
            where Recency = 1
            order by Period, FileName;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        var files = await connection.QueryAsync<SourceFile>(
            new CommandDefinition(Sql, new { Kind = kind.ToString() }, cancellationToken: cancellationToken));
        return files.AsList();
    }

    public Task<MemoryStream> OpenAsync(SourceFile file, CancellationToken cancellationToken) =>
        storage.OpenAsync(file.BlobName, cancellationToken);

    /// <summary>Records the file as read, in the same transaction that saves its content.</summary>
    public static async Task MarkImportedAsync(
        SourceFile file,
        string? fundListHash,
        SqlConnection connection,
        SqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        const string Sql = """
            update ingestion.SourceFile
            set Status = 'Imported', RejectionReason = null, FundListHash = @FundListHash, ImportedAt = sysutcdatetime()
            where SourceFileId = @SourceFileId;
            """;
        await connection.ExecuteAsync(new CommandDefinition(
            Sql, new { file.SourceFileId, FundListHash = fundListHash }, transaction, cancellationToken: cancellationToken));
    }

    public async Task MarkRejectedAsync(SourceFile file, string reason, CancellationToken cancellationToken)
    {
        const string Sql = """
            update ingestion.SourceFile
            set Status = 'Rejected', RejectionReason = @Reason
            where SourceFileId = @SourceFileId;
            """;
        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            Sql,
            new { file.SourceFileId, Reason = reason.Length <= MaxReasonLength ? reason : reason[..MaxReasonLength] },
            cancellationToken: cancellationToken));
    }
}
