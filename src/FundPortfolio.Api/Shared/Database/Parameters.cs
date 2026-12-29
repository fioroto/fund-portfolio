using Dapper;

namespace FundPortfolio.Api.Shared.Database;

internal static class Parameters
{
    /// <summary>With the type of the column. Otherwise SQL Server converts the whole column to compare it, and ignores the index.</summary>
    public static DbString Cnpj(string value) => new() { Value = value, IsAnsi = true, IsFixedLength = true, Length = 14 };
}
