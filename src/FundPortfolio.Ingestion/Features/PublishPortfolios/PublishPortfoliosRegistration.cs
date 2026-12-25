using FundPortfolio.Ingestion.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FundPortfolio.Ingestion.Features.PublishPortfolios;

internal static class PublishPortfoliosRegistration
{
    public static IServiceCollection AddPublishPortfolios(this IServiceCollection services)
    {
        services.AddValidatedOptions<PublishPortfoliosOptions>(PublishPortfoliosOptions.Section);
        services.AddSingleton<PublishPortfoliosStore>();
        return services.AddSingleton<PublishPortfoliosHandler>();
    }
}
