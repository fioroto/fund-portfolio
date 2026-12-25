using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Ingestion.Shared.SourceFiles;

internal sealed class SourceFileStorageOptions : IValidatableObject
{
    public const string Section = "Storage";

    /// <summary>Address of the storage account, opened with the identity of the workload.</summary>
    public Uri? ServiceUri { get; set; }

    /// <summary>Only for the local emulator and the tests.</summary>
    public string? ConnectionString { get; set; }

    [Required]
    public string ContainerName { get; set; } = "cvm-source-files";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ServiceUri is null == string.IsNullOrEmpty(ConnectionString))
        {
            yield return new ValidationResult($"Set either {Section}:{nameof(ServiceUri)} or {Section}:{nameof(ConnectionString)}.");
        }
    }
}
