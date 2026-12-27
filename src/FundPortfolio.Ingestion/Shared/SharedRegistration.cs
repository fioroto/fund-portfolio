using Azure.Identity;
using Azure.Storage.Blobs;
using FundPortfolio.Ingestion.Shared.Database;
using FundPortfolio.Ingestion.Shared.Execution;
using FundPortfolio.Ingestion.Shared.SourceFiles;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace FundPortfolio.Ingestion.Shared;

internal static class SharedRegistration
{
    public static IServiceCollection AddShared(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<DatabaseOptions>(DatabaseOptions.Section);
        services.AddValidatedOptions<SourceFileStorageOptions>(SourceFileStorageOptions.Section);
        services.TryAddSingleton(TimeProvider.System);

        DapperConfiguration.Apply(configuration.GetSection(DatabaseOptions.Section).Get<DatabaseOptions>()?.CommandTimeoutInSeconds
            ?? new DatabaseOptions().CommandTimeoutInSeconds);
        services.AddSingleton<SqlConnectionFactory>();

        services.AddSingleton(CreateContainerClient);
        services.AddSingleton<SourceFileStorage>();
        services.AddSingleton<SourceFileCatalog>();

        services.AddSingleton<RunLock>();
        services.AddSingleton<FeatureRunner>();
        return services;
    }

    /// <summary>Binds a configuration section and checks it when the program starts, before any download.</summary>
    public static void AddValidatedOptions<TOptions>(this IServiceCollection services, string section)
        where TOptions : class =>
        services.AddOptions<TOptions>().BindConfiguration(section).ValidateDataAnnotations().ValidateOnStart();

    private static BlobContainerClient CreateContainerClient(IServiceProvider provider)
    {
        var options = provider.GetRequiredService<IOptions<SourceFileStorageOptions>>().Value;
        var service = options.ServiceUri is { } serviceUri
            ? new BlobServiceClient(serviceUri, new DefaultAzureCredential())
            : new BlobServiceClient(options.ConnectionString);
        return service.GetBlobContainerClient(options.ContainerName);
    }
}
