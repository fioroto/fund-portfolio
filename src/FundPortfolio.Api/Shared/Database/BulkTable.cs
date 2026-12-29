using System.Data;
using Microsoft.Data.SqlClient;

namespace FundPortfolio.Api.Shared.Database;

/// <summary>Writes many rows of one type to one table, inside the caller's transaction.</summary>
internal sealed class BulkTable<T>(string tableName)
{
    private readonly List<(string Name, Type Type, Func<T, object?> Read)> _columns = [];

    public BulkTable<T> Column<TValue>(string name, Func<T, TValue> read)
    {
        _columns.Add((name, DatabaseType(typeof(TValue)), row => read(row)));
        return this;
    }

    public async Task WriteAsync(SqlConnection connection, SqlTransaction transaction, IEnumerable<T> rows, CancellationToken cancellationToken)
    {
        // Checking constraints also spares the identity of the API from needing permission to alter tables.
        using var bulkCopy = new SqlBulkCopy(connection, SqlBulkCopyOptions.CheckConstraints, transaction) { DestinationTableName = tableName };
        using var table = new DataTable();
        foreach (var (name, type, _) in _columns)
        {
            table.Columns.Add(name, type);
            bulkCopy.ColumnMappings.Add(name, name);
        }

        foreach (var row in rows)
        {
            table.Rows.Add([.. _columns.Select(column => ToDatabase(column.Read(row)))]);
        }

        await bulkCopy.WriteToServerAsync(table, cancellationToken);
    }

    private static Type DatabaseType(Type type)
    {
        var actual = Nullable.GetUnderlyingType(type) ?? type;
        if (actual.IsEnum)
        {
            return typeof(string);
        }

        return actual == typeof(DateOnly) ? typeof(DateTime) : actual;
    }

    private static object ToDatabase(object? value) => value switch
    {
        null => DBNull.Value,
        Enum item => item.ToString(),
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        _ => value,
    };
}
