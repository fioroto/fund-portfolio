namespace FundPortfolio.Ingestion.Shared.SourceFiles;

/// <summary>One version of one file published by CVM.</summary>
internal sealed record SourceFile(
    int SourceFileId,
    SourceFileKind Kind,
    string FileName,
    string Period,
    string BlobName,
    SourceFileStatus Status,
    string? FundListHash);
