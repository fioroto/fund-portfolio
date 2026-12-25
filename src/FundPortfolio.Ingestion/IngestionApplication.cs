using FundPortfolio.Ingestion.Features.DownloadSourceFiles;
using FundPortfolio.Ingestion.Features.ExpandPortfolios;
using FundPortfolio.Ingestion.Features.ImportPortfolios;
using FundPortfolio.Ingestion.Features.MatchIssuers;
using FundPortfolio.Ingestion.Features.MigrateDatabase;
using FundPortfolio.Ingestion.Features.NameAssets;
using FundPortfolio.Ingestion.Features.PublishPortfolios;
using FundPortfolio.Ingestion.Shared;
using FundPortfolio.Ingestion.Shared.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace FundPortfolio.Ingestion;

/// <summary>The composition of the program: the only place that knows every slice and their order.</summary>
internal static partial class IngestionApplication
{
    private const string Reprocess = "reprocess";

    private static readonly Type[] ProcessingHandlers =
    [
        typeof(ImportPortfoliosHandler),
        typeof(MatchIssuersHandler),
        typeof(NameAssetsHandler),
        typeof(ExpandPortfoliosHandler),
        typeof(PublishPortfoliosHandler),
    ];

    /// <summary>The slices that each command runs, in order.</summary>
    private static readonly Dictionary<string, Type[]> Commands = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ingest"] = [typeof(DownloadSourceFilesHandler), .. ProcessingHandlers],
        [Reprocess] = ProcessingHandlers,
        ["migrate"] = [typeof(MigrateDatabaseHandler)],
    };

    public static string Usage => $"Usage: FundPortfolio.Ingestion {string.Join(" | ", Commands.Keys)}";

    public static bool IsKnown(string? command) => command is not null && Commands.ContainsKey(command);

    public static HostApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Services
            .AddShared(builder.Configuration)
            .AddDownloadSourceFiles()
            .AddImportPortfolios()
            .AddMatchIssuers()
            .AddNameAssets()
            .AddExpandPortfolios()
            .AddPublishPortfolios()
            .AddMigrateDatabase();
        if (Reprocess.Equals(args.FirstOrDefault(), StringComparison.OrdinalIgnoreCase))
        {
            builder.Services.Configure<ImportPortfoliosOptions>(options => options.RereadAll = true);
        }

        AddTelemetry(builder);
        return builder;
    }

    /// <summary>Runs one command and returns whether every slice finished without problems.</summary>
    public static Task<bool> RunAsync(IHost host, string command) => RunAsync(host, Commands[command]);

    public static async Task<bool> RunAsync(IHost host, IEnumerable<Type> handlers)
    {
        try
        {
            // Starting the host validates the configuration and turns the telemetry on.
            await host.StartAsync();
            var stopping = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
            var features = handlers.Select(handler => (IFeatureHandler)host.Services.GetRequiredService(handler));
            return await host.Services.GetRequiredService<FeatureRunner>().RunAsync(features, stopping);
        }
        catch (Exception exception)
        {
            // A wrong setting, a database that does not answer, or the cluster stopping the program. Without this,
            // .NET would end with a code that looks like a crash, and with a log that no tool can read.
            LogStopped(host.Services.GetRequiredService<ILogger<FeatureRunner>>(), exception);
            return false;
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [LoggerMessage(LogLevel.Critical, "The run stopped before its end.")]
    private static partial void LogStopped(ILogger logger, Exception exception);

    private static void AddTelemetry(HostApplicationBuilder builder)
    {
        if (string.IsNullOrEmpty(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            return;
        }

        builder.Logging.AddOpenTelemetry(logging => logging.IncludeFormattedMessage = true);
        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing => tracing.AddSource(IngestionTelemetry.Name).AddHttpClientInstrumentation().AddSqlClientInstrumentation())
            .WithMetrics(metrics => metrics.AddMeter(IngestionTelemetry.Name).AddHttpClientInstrumentation())
            .UseOtlpExporter();
    }
}
