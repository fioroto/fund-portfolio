using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Api.Shared.Database;

internal sealed class DatabaseOptions
{
    public const string Section = "Database";

    [Required]
    public string ConnectionString { get; set; } = string.Empty;
}
