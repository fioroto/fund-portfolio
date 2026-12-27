namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

/// <summary>
/// Reads the whole body before handing the response over. A transfer cut in the middle then fails inside the
/// retry policy, which sits outside this handler and would otherwise only see the headers.
/// </summary>
internal sealed class CompleteResponseHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        try
        {
            var announced = response.Content.Headers.ContentLength;
            var received = (await response.Content.ReadAsByteArrayAsync(cancellationToken)).LongLength;
            return announced is null || announced == received
                ? response
                : throw new HttpRequestException($"The transfer stopped at {received} of {announced} bytes.");
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }
}
