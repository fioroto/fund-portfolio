using FundPortfolio.Ingestion.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;

namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

internal static class DownloadSourceFilesRegistration
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan TotalTimeout = TimeSpan.FromMinutes(5);

    public static IServiceCollection AddDownloadSourceFiles(this IServiceCollection services)
    {
        services.AddValidatedOptions<DownloadSourceFilesOptions>(DownloadSourceFilesOptions.Section);
        services.AddSingleton<DownloadSourceFilesHandler>();
        services.AddSingleton<DownloadSourceFilesStore>();
        services.AddTransient<CompleteResponseHandler>();

        var client = services.AddHttpClient<CvmClient>((provider, httpClient) =>
        {
            httpClient.BaseAddress = provider.GetRequiredService<IOptions<DownloadSourceFilesOptions>>().Value.BaseAddress;
            httpClient.Timeout = Timeout.InfiniteTimeSpan;
        });
        client.UseSocketsHttpHandler((handler, _) => handler.ConnectTimeout = ConnectTimeout);

        // From the outside in: total time, new attempts, time of each attempt, and only then the whole body.
        client.AddResilienceHandler("cvm", (pipeline, context) => pipeline
            .AddTimeout(TotalTimeout)
            .AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 3,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = context.ServiceProvider.GetRequiredService<IOptions<DownloadSourceFilesOptions>>().Value.RetryDelay,
            })
            .AddTimeout(AttemptTimeout));
        client.AddHttpMessageHandler<CompleteResponseHandler>();
        return services;
    }
}
