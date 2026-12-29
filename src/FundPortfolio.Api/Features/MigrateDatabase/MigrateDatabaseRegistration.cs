namespace FundPortfolio.Api.Features.MigrateDatabase;

internal static class MigrateDatabaseRegistration
{
    public static IServiceCollection AddMigrateDatabase(this IServiceCollection services)
    {
        services.AddOptions<FundListOptions>().BindConfiguration(FundListOptions.Section).ValidateDataAnnotations();
        return services.AddSingleton<DatabaseMigration>();
    }
}
