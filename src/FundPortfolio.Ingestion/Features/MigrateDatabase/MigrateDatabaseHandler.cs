using System.Reflection;
using DbUp;
using DbUp.Engine;
using DbUp.Support;
using FundPortfolio.Ingestion.Shared.Database;
using FundPortfolio.Ingestion.Shared.Execution;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FundPortfolio.Ingestion.Features.MigrateDatabase;

/// <summary>
/// Creates and updates tables and views. Scripts <c>0001_*.sql</c> run once, in order; scripts <c>R010_*.sql</c>
/// describe views and run on every migration.
/// </summary>
internal sealed class MigrateDatabaseHandler(
    IOptions<DatabaseOptions> database,
    IOptions<MigrateDatabaseOptions> fundList,
    ILoggerFactory loggerFactory) : IFeatureHandler
{
    private const string RepeatableScriptMark = ".R";

    private static readonly string ScriptFolder = $"{typeof(MigrateDatabaseHandler).Namespace}.Scripts";

    public Task<FeatureResult> HandleAsync(CancellationToken cancellationToken)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var upgrader = DeployChanges.To
            .SqlDatabase(database.Value.ConnectionString)
            .WithScriptsEmbeddedInAssembly(
                assembly,
                name => name.StartsWith(ScriptFolder, StringComparison.Ordinal) && !IsRepeatable(name),
                new SqlScriptOptions { ScriptType = ScriptType.RunOnce, RunGroupOrder = 1 })
            .WithScriptsEmbeddedInAssembly(
                assembly,
                name => name.StartsWith(ScriptFolder, StringComparison.Ordinal) && IsRepeatable(name),
                new SqlScriptOptions { ScriptType = ScriptType.RunAlways, RunGroupOrder = 2 })
            .WithVariables(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["FundListTable"] = fundList.Value.Table,
                ["FundListCnpjColumn"] = fundList.Value.CnpjColumn,
                ["FundListTickerColumn"] = fundList.Value.TickerColumn,
                ["FundListNameColumn"] = fundList.Value.NameColumn,
            })
            .WithTransactionPerScript()
            .WithExecutionTimeout(TimeSpan.FromSeconds(database.Value.CommandTimeoutInSeconds))
            .LogTo(loggerFactory)
            .Build();

        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
        {
            throw new InvalidOperationException($"Script {result.ErrorScript?.Name} failed.", result.Error);
        }

        var scripts = result.Scripts.Count();
        return Task.FromResult(new FeatureResult(Read: scripts, Written: scripts));
    }

    private static bool IsRepeatable(string name) =>
        name.AsSpan(ScriptFolder.Length).StartsWith(RepeatableScriptMark, StringComparison.Ordinal);
}
