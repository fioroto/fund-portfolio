using FundPortfolio.Ingestion.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FundPortfolio.Ingestion.Features.MigrateDatabase;

internal static class MigrateDatabaseRegistration
{
    public static IServiceCollection AddMigrateDatabase(this IServiceCollection services)
    {
        services.AddValidatedOptions<MigrateDatabaseOptions>(MigrateDatabaseOptions.Section);
        return services.AddSingleton<MigrateDatabaseHandler>();
    }
}
