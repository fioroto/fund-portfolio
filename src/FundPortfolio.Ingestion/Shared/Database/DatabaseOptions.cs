using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Ingestion.Shared.Database;

internal sealed class DatabaseOptions
{
    public const string Section = "Database";

    [Required]
    public string ConnectionString { get; set; } = string.Empty;

    [Range(30, 3600)]
    public int CommandTimeoutInSeconds { get; set; } = 300;
}
