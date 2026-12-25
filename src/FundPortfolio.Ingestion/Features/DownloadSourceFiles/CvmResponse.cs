namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

/// <summary>A new version of a file, or one of the two answers without content.</summary>
internal sealed record CvmResponse(ReadOnlyMemory<byte> Content, string? ETag, DateTimeOffset? LastModified)
{
    /// <summary>The stored version is still the current one.</summary>
    public static readonly CvmResponse NotModified = new(default, null, null);

    /// <summary>CVM does not have the file.</summary>
    public static readonly CvmResponse NotFound = new(default, null, null);
}
