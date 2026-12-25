using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace FundPortfolio.Ingestion.Shared.Database;

/// <summary>Opens connections, trying again when the server is momentarily unavailable.</summary>
internal sealed class SqlConnectionFactory(IOptions<DatabaseOptions> options)
{
    private static readonly SqlRetryLogicBaseProvider OpenRetry = SqlConfigurableRetryFactory.CreateExponentialRetryProvider(
        new SqlRetryLogicOption
        {
            NumberOfTries = 5,
            DeltaTime = TimeSpan.FromSeconds(2),
            MaxTimeInterval = TimeSpan.FromSeconds(30),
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
