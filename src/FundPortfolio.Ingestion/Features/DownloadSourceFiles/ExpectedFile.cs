using FundPortfolio.Ingestion.Shared.SourceFiles;

namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

/// <summary>A file that CVM should have today.</summary>
/// <param name="Kind">What the file holds.</param>
/// <param name="RelativePath">Its address on the server.</param>
/// <param name="Period">The month or year it covers, or empty.</param>
/// <param name="MayBeMissing">Whether CVM may not have created it yet.</param>
internal sealed record ExpectedFile(SourceFileKind Kind, string RelativePath, string Period, bool MayBeMissing)
{
    public string FileName => Path.GetFileName(RelativePath);
}
