namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

/// <summary>The version of a file that is in use.</summary>
internal sealed record KnownVersion(string FileName, string ContentHash, string? ETag);
