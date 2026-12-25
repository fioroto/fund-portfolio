using System.IO.Compression;
using System.Text;

namespace FundPortfolio.Tests.Support;

/// <summary>Real excerpts of the files about the companies behind the assets of <see cref="CdaExcerpt"/>.</summary>
internal static class CompanyExcerpt
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Excerpts");

    /// <summary>The register, <c>cad_cia_aberta.csv</c>.</summary>
    public static byte[] Register() => File.ReadAllBytes(Path.Combine(Folder, "cad_cia_aberta.csv"));

    /// <summary>The registration forms, <c>fca_cia_aberta_2026.zip</c>.</summary>
    public static byte[] RegistrationForms() => Zip("fca_cia_aberta_2026", content => content);

    /// <summary>The reference forms, <c>fre_cia_aberta_2026.zip</c>.</summary>
    public static byte[] ReferenceForms() => Zip("fre_cia_aberta_2026", content => content);

    public static byte[] ReferenceForms(string oldText, string newText) =>
        Zip("fre_cia_aberta_2026", content => content.Replace(oldText, newText, StringComparison.Ordinal));

    private static byte[] Zip(string folder, Func<string, string> change)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var path in Directory.EnumerateFiles(Path.Combine(Folder, folder)).Order(StringComparer.Ordinal))
            {
                using var writer = new StreamWriter(zip.CreateEntry(Path.GetFileName(path)).Open(), Encoding.Latin1);
                writer.Write(change(File.ReadAllText(path, Encoding.Latin1)));
            }
        }

        return stream.ToArray();
    }
}
