using FundPortfolio.Ingestion.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FundPortfolio.Ingestion.Features.ExpandPortfolios;

internal static class ExpandPortfoliosRegistration
{
    public static IServiceCollection AddExpandPortfolios(this IServiceCollection services)
    {
        services.AddValidatedOptions<ExpandPortfoliosOptions>(ExpandPortfoliosOptions.Section);
        services.AddSingleton<ExpandPortfoliosStore>();
        return services.AddSingleton<ExpandPortfoliosHandler>();
    }
}
