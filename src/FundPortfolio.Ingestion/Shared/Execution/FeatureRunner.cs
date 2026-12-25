using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace FundPortfolio.Ingestion.Shared.Execution;

/// <summary>Runs slices in order. One that fails does not stop the next, but the run ends as failed.</summary>
internal sealed partial class FeatureRunner(RunLock runLock, TimeProvider timeProvider, ILogger<FeatureRunner> logger)
{
    private const string HandlerSuffix = "Handler";

    private static readonly TimeSpan LockTimeout = TimeSpan.FromMinutes(1);

    /// <summary>Returns whether every slice finished without problems.</summary>
    public async Task<bool> RunAsync(IEnumerable<IFeatureHandler> features, CancellationToken cancellationToken)
    {
        await using var acquired = await runLock.TryAcquireAsync(LockTimeout, cancellationToken);
        if (acquired is null)
        {
            LogAnotherRun(logger);
            return false;
        }

        var succeeded = true;
        foreach (var feature in features)
        {
            succeeded &= await RunAsync(feature, cancellationToken);
        }

        return succeeded;
    }

    private async Task<bool> RunAsync(IFeatureHandler feature, CancellationToken cancellationToken)
    {
        var name = feature.GetType().Name;
        name = name.EndsWith(HandlerSuffix, StringComparison.Ordinal) ? name[..^HandlerSuffix.Length] : name;

        using var activity = IngestionTelemetry.Activities.StartActivity(name);
        var startedAt = timeProvider.GetTimestamp();
        FeatureResult? result = null;
        try
        {
            result = await feature.HandleAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFeatureFailed(logger, name, exception);
            activity?.AddException(exception);
        }

        var duration = timeProvider.GetElapsedTime(startedAt);
        IngestionTelemetry.Record(name, duration, result);
        var succeeded = result is { Failures.Count: 0 };
        activity?.SetStatus(succeeded ? ActivityStatusCode.Ok : ActivityStatusCode.Error);
        if (result is null)
        {
            return false;
        }

        foreach (var failure in result.Failures)
        {
            LogProblem(logger, name, failure);
        }

        LogFeatureFinished(logger, name, duration.TotalSeconds, result.Read, result.Written, result.Rejected);
        return succeeded;
    }

    [LoggerMessage(LogLevel.Information, "{Feature} finished in {Seconds:F1} s: {Read} read, {Written} written, {Rejected} rejected.")]
    private static partial void LogFeatureFinished(ILogger logger, string feature, double seconds, int read, int written, int rejected);

    [LoggerMessage(LogLevel.Error, "{Feature}: {Problem}")]
    private static partial void LogProblem(ILogger logger, string feature, string problem);

    [LoggerMessage(LogLevel.Error, "{Feature} failed. The next slices still run, with what is already in the database.")]
    private static partial void LogFeatureFailed(ILogger logger, string feature, Exception exception);

    [LoggerMessage(LogLevel.Error, "Another run is using this database.")]
    private static partial void LogAnotherRun(ILogger logger);
}
