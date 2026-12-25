using System.IO.Compression;
using System.Text.RegularExpressions;

namespace FundPortfolio.Ingestion.Shared.Cvm;

/// <summary>
/// A zip of CVM: one CSV for each subject, with the period at the end of the name, as in
/// <c>cda_fi_BLC_1_202611.csv</c> and <c>fca_cia_aberta_geral_2026.csv</c>.
/// </summary>
internal sealed partial class CvmZip : IDisposable
{
    private readonly ZipArchive _zip;

    private CvmZip(ZipArchive zip) => _zip = zip;

    /// <exception cref="InvalidDataException">The content is not a zip, or it is damaged.</exception>
    public static CvmZip Open(Stream content) => new(new ZipArchive(content, ZipArchiveMode.Read));

    /// <param name="name">The name without the period, such as <c>cda_fi_BLC_1</c>.</param>
    /// <exception cref="InvalidDataException">The zip does not have the file.</exception>
    public CvmCsvReader OpenCsv(string name) =>
        TryOpenCsv(name) ?? throw new InvalidDataException($"The zip does not have {name}.");

    public CvmCsvReader? TryOpenCsv(string name)
    {
        var entry = _zip.Entries.FirstOrDefault(entry => Period().Replace(entry.Name, string.Empty) == name);
        return entry is null ? null : CvmCsvReader.Open(entry.Open(), entry.Name);
    }

    public void Dispose() => _zip.Dispose();

    [GeneratedRegex(@"_\d{4,6}\.csv$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Period();
}
