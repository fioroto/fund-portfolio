using Microsoft.Extensions.DependencyInjection;

namespace FundPortfolio.Ingestion.Features.NameAssets;

internal static class NameAssetsRegistration
{
    public static IServiceCollection AddNameAssets(this IServiceCollection services) =>
        services.AddSingleton<NameAssetsStore>().AddSingleton<NameAssetsHandler>();
}
