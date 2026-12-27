using System.Data;
using Dapper;
using FundPortfolio.Ingestion.Shared.Database;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Ingestion.Shared.Execution;

/// <summary>Keeps two runs from working on the same database at the same time.</summary>
internal sealed class RunLock(SqlConnectionFactory connections)
{
    private const string Resource = "FundPortfolio.Ingestion";

    /// <summary>Holds the lock until the result is disposed, or returns null when another run has it.</summary>
    public async Task<IAsyncDisposable?> TryAcquireAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var connection = await connections.OpenAsync(cancellationToken);
        var parameters = new DynamicParameters(new
        {
            Resource,
            LockMode = "Exclusive",
            LockOwner = "Session",
            LockTimeout = (int)timeout.TotalMilliseconds,
        });
        parameters.Add("Result", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);
        await connection.ExecuteAsync(new CommandDefinition(
            "sp_getapplock", parameters, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        if (parameters.Get<int>("Result") >= 0)
        {
            return new Releaser(connection);
        }

        await connection.DisposeAsync();
        return null;
    }

    private sealed class Releaser(SqlConnection connection) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            // The lock belongs to the session. Closing alone would return the session to the pool still locked.
            await connection.ExecuteAsync("sp_releaseapplock", new { Resource, LockOwner = "Session" }, commandType: CommandType.StoredProcedure);
            await connection.DisposeAsync();
        }
    }
}
