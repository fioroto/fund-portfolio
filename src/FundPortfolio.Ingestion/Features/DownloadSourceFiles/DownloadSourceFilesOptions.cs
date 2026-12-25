using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

internal sealed class DownloadSourceFilesOptions
{
    public const string Section = "DownloadSourceFiles";

    [Required]
    public Uri BaseAddress { get; set; } = new("https://dados.cvm.gov.br/dados/");

    /// <summary>CVM rebuilds the portfolios of the last twelve months, because hidden positions open with time.</summary>
    [Range(1, 60)]
    public int MonthsToKeepUpToDate { get; set; } = 12;

    /// <summary>Old registration forms still name the issuers of debentures that have not matured.</summary>
    [Range(2010, 2100)]
    public int FirstCompanyFormYear { get; set; } = 2010;

    [Range(2018, 2100)]
    public int FirstReferenceFormYear { get; set; } = 2018;

    /// <summary>Wait before the first new attempt. It doubles at each attempt.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(5);
}
