using FundPortfolio.Ingestion.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

internal static class ImportPortfoliosRegistration
{
    public static IServiceCollection AddImportPortfolios(this IServiceCollection services)
    {
        services.AddValidatedOptions<ImportPortfoliosOptions>(ImportPortfoliosOptions.Section);
        services.AddSingleton<ImportPortfoliosStore>();
        return services.AddSingleton<ImportPortfoliosHandler>();
    }
}
