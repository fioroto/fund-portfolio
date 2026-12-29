using Microsoft.AspNetCore.Authorization;

namespace FundPortfolio.Api;

/// <summary>Who may call the API: a program with a token that has the role. The settings of the token are in Authentication:Schemes:Bearer.</summary>
internal static class AccessControl
{
    public const string Role = "Portfolios.Write";

    public static IServiceCollection AddAccessControl(this IServiceCollection services)
    {
        services.AddAuthentication().AddJwtBearer();

        // It is the policy of every address that does not say otherwise, so a new one is born closed.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireRole(Role).Build());
        return services;
    }
}
