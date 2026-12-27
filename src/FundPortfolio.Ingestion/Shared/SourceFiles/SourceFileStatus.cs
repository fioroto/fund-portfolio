namespace FundPortfolio.Ingestion.Shared.SourceFiles;

internal enum SourceFileStatus
{
    /// <summary>Stored in the blob container and not read yet.</summary>
    Downloaded,

    /// <summary>Read by the slice that uses it.</summary>
    Imported,

    /// <summary>Unreadable or in another format: the previous version stays in use, and CVM is asked again.</summary>
    Rejected,
}
