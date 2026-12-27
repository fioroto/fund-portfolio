using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace FundPortfolio.Ingestion.Shared.Execution;

/// <summary>Traces and metrics of each slice, exported when an OpenTelemetry endpoint is configured.</summary>
internal static class IngestionTelemetry
{
    public const string Name = "FundPortfolio.Ingestion";

    public static readonly ActivitySource Activities = new(Name);

    private const string FeatureTag = "feature";

    private static readonly Meter Meter = new(Name);
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("feature.duration", "s", "Duration of a slice.");
    private static readonly Counter<long> ItemsRead = Meter.CreateCounter<long>("feature.items.read", "{item}", "Items read by a slice.");
    private static readonly Counter<long> ItemsWritten = Meter.CreateCounter<long>("feature.items.written", "{item}", "Items created or changed by a slice.");
    private static readonly Counter<long> ItemsRejected = Meter.CreateCounter<long>("feature.items.rejected", "{item}", "Items a slice recorded as not usable.");
    private static readonly Counter<long> FeatureFailures = Meter.CreateCounter<long>("feature.failures", "{failure}", "Problems that made the run end with an error.");

    public static void Record(string feature, TimeSpan duration, FeatureResult? result)
    {
        var tag = new KeyValuePair<string, object?>(FeatureTag, feature);
        Duration.Record(duration.TotalSeconds, tag);
        ItemsRead.Add(result?.Read ?? 0, tag);
        ItemsWritten.Add(result?.Written ?? 0, tag);
        ItemsRejected.Add(result?.Rejected ?? 0, tag);
        FeatureFailures.Add(result?.Failures.Count ?? 1, tag);
    }
}
