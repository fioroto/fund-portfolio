using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Ingestion.Shared.Database;

/// <summary>Takes blocks of ids from a sequence, so that a row and the rows that point to it are written together in bulk.</summary>
internal sealed class IdSequence(string name)
{
    /// <summary>Returns the first of <paramref name="count"/> consecutive ids.</summary>
    public async Task<int> ReserveAsync(int count, SqlConnection connection, SqlTransaction transaction, CancellationToken cancellationToken)
    {
        var parameters = new DynamicParameters();
        parameters.Add("sequence_name", name);
        parameters.Add("range_size", count, DbType.Int64);
        parameters.Add("range_first_value", dbType: DbType.Object, direction: ParameterDirection.Output);
        await connection.ExecuteAsync(new CommandDefinition(
            "sys.sp_sequence_get_range", parameters, transaction, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
        return parameters.Get<int>("range_first_value");
    }
}
