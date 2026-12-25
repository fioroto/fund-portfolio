using System.Data;
using Dapper;

namespace FundPortfolio.Ingestion.Shared.Database;

/// <summary>Teaches Dapper the value types of this project.</summary>
internal static class DapperConfiguration
{
    public static void Apply(int commandTimeoutInSeconds)
    {
        SqlMapper.Settings.CommandTimeout = commandTimeoutInSeconds;
        SqlMapper.AddTypeHandler(new CnpjHandler());
        SqlMapper.AddTypeHandler(new AssetKeyHandler());
        SqlMapper.AddTypeHandler(new DateOnlyHandler());
    }

    private sealed class CnpjHandler : SqlMapper.TypeHandler<Cnpj>
    {
        public override Cnpj Parse(object value) => Cnpj.Parse((string)value);

        public override void SetValue(IDbDataParameter parameter, Cnpj value)
        {
            parameter.DbType = DbType.AnsiStringFixedLength;
            parameter.Size = Cnpj.Length;
            parameter.Value = value.Value;
        }
    }

    private sealed class AssetKeyHandler : SqlMapper.TypeHandler<AssetKey>
    {
        public override AssetKey Parse(object value) => new((string)value);

        public override void SetValue(IDbDataParameter parameter, AssetKey value)
        {
            parameter.DbType = DbType.AnsiString;
            parameter.Size = AssetKey.MaxLength;
            parameter.Value = value.Value;
        }
    }

    private sealed class DateOnlyHandler : SqlMapper.TypeHandler<DateOnly>
    {
        public override DateOnly Parse(object value) =>
            value is DateOnly date ? date : DateOnly.FromDateTime((DateTime)value);

        public override void SetValue(IDbDataParameter parameter, DateOnly value)
        {
            parameter.DbType = DbType.Date;
            parameter.Value = value.ToDateTime(TimeOnly.MinValue);
        }
    }
}
