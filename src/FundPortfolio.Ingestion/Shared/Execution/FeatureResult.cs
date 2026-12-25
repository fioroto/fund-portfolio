namespace FundPortfolio.Ingestion.Shared.Execution;

/// <summary>What a slice did.</summary>
/// <param name="Read">Items read.</param>
/// <param name="Written">Items created or changed.</param>
/// <param name="Rejected">Items recorded as not usable, such as a portfolio that does not add up.</param>
internal sealed record FeatureResult(int Read, int Written, int Rejected = 0)
{
    /// <summary>
    /// Problems that somebody has to look at, such as a file in another format. They do not stop the other
    /// slices, but the program ends with an error.
    /// </summary>
    public IReadOnlyList<string> Failures { get; init; } = [];
}
