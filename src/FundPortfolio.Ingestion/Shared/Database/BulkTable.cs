using System.Data;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Ingestion.Shared.Database;

/// <summary>Writes many rows of one type to one table, in batches, inside the caller's transaction.</summary>
internal sealed class BulkTable<T>(string tableName)
{
    private const int BatchSize = 20_000;

    private readonly List<(string Name, Type Type, Func<T, object?> Read)> _columns = [];

    public BulkTable<T> Column<TValue>(string name, Func<T, TValue> read)
    {
        _columns.Add((name, DatabaseType(typeof(TValue)), row => read(row)));
        return this;
    }

    public async Task WriteAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        IEnumerable<T> rows,
        CancellationToken cancellationToken)
    {
        // Checking constraints also spares the ingestion user from needing permission to alter tables.
        using var bulkCopy = new SqlBulkCopy(connection, SqlBulkCopyOptions.CheckConstraints, transaction)
        {
            DestinationTableName = tableName,
            BulkCopyTimeout = 0,
        };
        using var table = new DataTable();
        foreach (var (name, type, _) in _columns)
        {
            table.Columns.Add(name, type);
            bulkCopy.ColumnMappings.Add(name, name);
        }

        foreach (var batch in rows.Chunk(BatchSize))
        {
            table.Clear();
            table.BeginLoadData();
            foreach (var row in batch)
            {
                table.Rows.Add([.. _columns.Select(column => ToDatabase(column.Read(row)))]);
            }

            table.EndLoadData();
            await bulkCopy.WriteToServerAsync(table, cancellationToken);
        }
    }

    private static Type DatabaseType(Type type)
    {
        var actual = Nullable.GetUnderlyingType(type) ?? type;
        if (actual == typeof(Cnpj) || actual == typeof(AssetKey) || actual.IsEnum)
        {
            return typeof(string);
        }

        return actual == typeof(DateOnly) ? typeof(DateTime) : actual;
    }

    private static object ToDatabase(object? value) => value switch
    {
        null => DBNull.Value,
        Cnpj cnpj => cnpj.Value,
        AssetKey key => key.Value,
        Enum item => item.ToString(),
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        _ => value,
    };
}
