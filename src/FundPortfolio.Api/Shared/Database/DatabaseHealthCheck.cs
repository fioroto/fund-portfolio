using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FundPortfolio.Api.Shared.Database;

/// <summary>Whether the database answers.</summary>
internal sealed class DatabaseHealthCheck(SqlConnectionFactory connections) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
