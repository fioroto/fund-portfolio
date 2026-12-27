using System.Security.Cryptography;

namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

/// <summary>A version of a file that CVM just sent.</summary>
internal sealed record NewVersion(
    string Kind,
    string FileName,
    string Period,
    string? ETag,
    DateTimeOffset? LastModified,
    string ContentHash,
    long SizeInBytes)
{
    /// <summary>The name holds the hash of the content, so one version never overwrites another.</summary>
    public string BlobName => $"{Path.GetFileNameWithoutExtension(FileName)}/{ContentHash}{Path.GetExtension(FileName)}";

    public static NewVersion Create(ExpectedFile file, CvmResponse response) => new(
        file.Kind.ToString(),
        file.FileName,
        file.Period,
        response.ETag,
        response.LastModified,
        Convert.ToHexStringLower(SHA256.HashData(response.Content.Span)),
        response.Content.Length);
}
