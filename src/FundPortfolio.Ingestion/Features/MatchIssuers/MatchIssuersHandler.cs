using FundPortfolio.Ingestion.Shared.Execution;
using FundPortfolio.Ingestion.Shared.SourceFiles;

namespace FundPortfolio.Ingestion.Features.MatchIssuers;

/// <summary>
/// Links the first letters of each code to the company that issued it. Starts from zero in every run: the files
/// are few, and a company that corrects its form changes the result of the others.
/// </summary>
internal sealed class MatchIssuersHandler(SourceFileCatalog files, MatchIssuersStore store) : IFeatureHandler
{
    private static readonly (SourceFileKind Kind, Func<Stream, CompanyFile> Read)[] Sources =
    [
        (SourceFileKind.CompanyRegister, CompanyReader.ReadRegister),
        (SourceFileKind.CompanyForm, CompanyReader.ReadRegistrationForms),
        (SourceFileKind.ReferenceForm, CompanyReader.ReadReferenceForms),
    ];

    public async Task<FeatureResult> HandleAsync(CancellationToken cancellationToken)
    {
        var read = new List<(SourceFile File, CompanyFile Content)>();
        var failures = new List<string>();
        foreach (var (kind, reader) in Sources)
        {
            read.AddRange(await ReadAsync(kind, reader, failures, cancellationToken));
        }

        var issuers = IssuerMatcher.Match(
            [.. read.Select(item => item.Content)], await store.ReadHeldSecuritiesAsync(cancellationToken));
        var changed = await store.SaveAsync(issuers, [.. read.Select(item => item.File)], cancellationToken);
        return new FeatureResult(read.Count, changed, failures.Count) { Failures = failures };
    }

    /// <summary>
    /// Reads the files of a kind. A broken file is refused, and then the version before it takes its place, so
    /// that no company loses its name.
    /// </summary>
    private async Task<IEnumerable<(SourceFile File, CompanyFile Content)>> ReadAsync(
        SourceFileKind kind, Func<Stream, CompanyFile> read, List<string> failures, CancellationToken cancellationToken)
    {
        var contents = new Dictionary<int, CompanyFile>();
        while (true)
        {
            var latest = await files.GetLatestAsync(kind, cancellationToken);
            var pending = latest.FirstOrDefault(file => !contents.ContainsKey(file.SourceFileId));
            if (pending is null)
            {
                return latest.Select(file => (file, contents[file.SourceFileId]));
            }

            try
            {
                await using var content = await files.OpenAsync(pending, cancellationToken);
                contents[pending.SourceFileId] = read(content);
            }
            catch (InvalidDataException exception)
            {
                await files.MarkRejectedAsync(pending, exception.Message, cancellationToken);
                failures.Add($"{pending.FileName} was rejected: {exception.Message}");
            }
        }
    }
}
