using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Ingestion.Features.MigrateDatabase;

/// <summary>Where the list of funds lives. The table belongs to another team, so the view adapts to its names.</summary>
internal sealed class MigrateDatabaseOptions
{
    public const string Section = "FundList";

    private const string Identifier = @"(\[[^\]\[]+\]|[A-Za-z_][A-Za-z0-9_]*)";

    /// <summary>Table or view, with up to three parts: <c>database.schema.table</c>.</summary>
    [Required]
    [RegularExpression("^" + Identifier + @"(\." + Identifier + "){0,2}$")]
    public string Table { get; set; } = "dbo.FundList";

    [Required]
    [RegularExpression("^" + Identifier + "$")]
    public string CnpjColumn { get; set; } = "Cnpj";

    [Required]
    [RegularExpression("^" + Identifier + "$")]
    public string TickerColumn { get; set; } = "Ticker";

    [Required]
    [RegularExpression("^" + Identifier + "$")]
    public string NameColumn { get; set; } = "FundName";
}
