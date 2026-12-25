using Microsoft.Extensions.DependencyInjection;

namespace FundPortfolio.Ingestion.Features.MatchIssuers;

internal static class MatchIssuersRegistration
{
    public static IServiceCollection AddMatchIssuers(this IServiceCollection services) =>
        services.AddSingleton<MatchIssuersStore>().AddSingleton<MatchIssuersHandler>();
}
