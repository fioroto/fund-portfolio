using Azure.Storage.Blobs;

namespace FundPortfolio.Ingestion.Shared.SourceFiles;

/// <summary>Keeps every file exactly as CVM published it, so that a portfolio can always be rebuilt.</summary>
internal sealed class SourceFileStorage(BlobContainerClient container)
{
    public async Task EnsureContainerAsync(CancellationToken cancellationToken) =>
        await container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);

    public async Task SaveAsync(string blobName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        await container.GetBlobClient(blobName).UploadAsync(new BinaryData(content), overwrite: true, cancellationToken);

    /// <summary>Loads the file in memory: the largest has 28 MB, and the container has no writable disk.</summary>
    public async Task<MemoryStream> OpenAsync(string blobName, CancellationToken cancellationToken)
    {
        var content = new MemoryStream();
        await container.GetBlobClient(blobName).DownloadToAsync(content, cancellationToken);
        content.Position = 0;
        return content;
    }
}
