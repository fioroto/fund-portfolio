using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace FundPortfolio.Api.Shared.Database;

/// <summary>Opens connections, trying again when the server is momentarily unavailable.</summary>
internal sealed class SqlConnectionFactory(IOptions<DatabaseOptions> options)
{
    private static readonly SqlRetryLogicBaseProvider OpenRetry = SqlConfigurableRetryFactory.CreateExponentialRetryProvider(
        new SqlRetryLogicOption
        {
            NumberOfTries = 3,
            DeltaTime = TimeSpan.FromSeconds(1),
            MaxTimeInterval = TimeSpan.FromSeconds(5),
        });

    public async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(options.Value.ConnectionString) { RetryLogicProvider = OpenRetry };
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
