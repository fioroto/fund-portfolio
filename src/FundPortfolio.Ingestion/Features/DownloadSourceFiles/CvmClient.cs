using System.Net;
using System.Net.Http.Headers;

namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

/// <summary>Asks CVM for a file, but only if it changed since the version already stored.</summary>
internal sealed class CvmClient(HttpClient httpClient)
{
    public async Task<CvmResponse> GetAsync(string relativePath, string? knownETag, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, relativePath);
        if (EntityTagHeaderValue.TryParse(knownETag, out var etag))
        {
            request.Headers.IfNoneMatch.Add(etag);
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);
        switch (response.StatusCode)
        {
            case HttpStatusCode.NotModified:
                return CvmResponse.NotModified;
            case HttpStatusCode.NotFound:
                return CvmResponse.NotFound;
            default:
                response.EnsureSuccessStatusCode();
                return new CvmResponse(
                    await response.Content.ReadAsByteArrayAsync(cancellationToken),
                    response.Headers.ETag?.ToString(),
                    response.Content.Headers.LastModified);
        }
    }
}
