using System.Reflection;
using DbUp;
using DbUp.Engine;
using DbUp.Support;
using FundPortfolio.Api.Shared.Database;
using Microsoft.Extensions.Options;

namespace FundPortfolio.Api.Features.MigrateDatabase;

/// <summary>
/// Creates and updates tables and views. Scripts <c>0001_*.sql</c> run once, in order; scripts <c>R010_*.sql</c>
/// describe views and run on every migration.
/// </summary>
internal sealed partial class DatabaseMigration(
    IOptions<DatabaseOptions> database, IOptions<FundListOptions> fundList, ILoggerFactory loggerFactory, ILogger<DatabaseMigration> logger)
{
    private const string RepeatableScriptMark = ".R";

    private static readonly TimeSpan ScriptTimeout = TimeSpan.FromMinutes(5);
    private static readonly string ScriptFolder = $"{typeof(DatabaseMigration).Namespace}.Scripts";

    /// <summary>Returns whether every script worked.</summary>
    public bool Run()
    {
        try
        {
            var result = Build().PerformUpgrade();
            if (!result.Successful)
            {
                LogFailed(logger, result.Error, result.ErrorScript?.Name);
            }

            return result.Successful;
        }
        catch (OptionsValidationException exception)
        {
            LogFailed(logger, exception, script: null);
            return false;
        }
    }

    private UpgradeEngine Build()
    {
        var assembly = Assembly.GetExecutingAssembly();
        return DeployChanges.To
            .SqlDatabase(database.Value.ConnectionString)
            .WithScriptsEmbeddedInAssembly(
                assembly, name => IsScript(name) && !IsRepeatable(name), new SqlScriptOptions { ScriptType = ScriptType.RunOnce, RunGroupOrder = 1 })
            .WithScriptsEmbeddedInAssembly(
                assembly, name => IsScript(name) && IsRepeatable(name), new SqlScriptOptions { ScriptType = ScriptType.RunAlways, RunGroupOrder = 2 })
            .WithVariables(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["FundListTable"] = fundList.Value.Table,
                ["FundListCnpjColumn"] = fundList.Value.CnpjColumn,
                ["FundListTickerColumn"] = fundList.Value.TickerColumn,
                ["FundListNameColumn"] = fundList.Value.NameColumn,
            })
            .WithTransactionPerScript()
            .WithExecutionTimeout(ScriptTimeout)
            .LogTo(loggerFactory)
            .Build();
    }

    private static bool IsScript(string name) => name.StartsWith(ScriptFolder, StringComparison.Ordinal);

    private static bool IsRepeatable(string name) => name.AsSpan(ScriptFolder.Length).StartsWith(RepeatableScriptMark, StringComparison.Ordinal);

    [LoggerMessage(LogLevel.Critical, "The migration stopped. Script: {Script}.")]
    private static partial void LogFailed(ILogger logger, Exception? exception, string? script);
}
