using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace FundPortfolio.Tests.Support;

/// <summary>
/// A real excerpt of the portfolios of November 2026, zipped like the file of CVM. Each test changes what it needs.
/// </summary>
internal sealed class CdaExcerpt
{
    public const string Bova11 = "10406511000161";
    public const string Ivvb11 = "19909560000191";
    public const string ShortTreasuryEtf = "62390395000133";
    public const string DebentureEtf = "59172415000195";
    public const string FeederFund = "13143665000104";
    public const string MasterFund = "20485420000112";

    private static readonly DateOnly OriginalMonth = new(2026, 11, 30);

    private readonly SortedDictionary<string, string> _files;
    private DateOnly _month = OriginalMonth;

    private CdaExcerpt(SortedDictionary<string, string> files) => _files = files;

    public static CdaExcerpt Load()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Excerpts", "cda_fi_202611");
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(folder))
        {
            files[Path.GetFileName(path).Replace("_202611.csv", string.Empty, StringComparison.Ordinal)] = File.ReadAllText(path, Encoding.Latin1);
        }

        return new CdaExcerpt(files);
    }

    /// <summary>Changes a text in every file. Fails when the text is not there, so that no test passes by accident.</summary>
    public CdaExcerpt Replace(string oldText, string newText)
    {
        Assert.Contains(_files.Values, content => content.Contains(oldText, StringComparison.Ordinal));
        foreach (var file in _files.Keys.ToList())
        {
            _files[file] = _files[file].Replace(oldText, newText, StringComparison.Ordinal);
        }

        return this;
    }

    /// <param name="file">Such as <c>cda_fi_BLC_4</c>. It is created when it does not exist.</param>
    /// <param name="line">The line, or the header of a new file.</param>
    public CdaExcerpt AddLine(string file, string line)
    {
        _files[file] = _files.GetValueOrDefault(file) + line + "\r\n";
        return this;
    }

    /// <summary>Removes every line of a fund, as when it did not deliver.</summary>
    public CdaExcerpt RemoveFund(string cnpj)
    {
        var formatted = $"{cnpj[..2]}.{cnpj[2..5]}.{cnpj[5..8]}/{cnpj[8..12]}-{cnpj[12..]}";
        foreach (var file in _files.Keys.ToList())
        {
            var lines = _files[file].Split("\r\n").Where(line => line.Split(';').ElementAtOrDefault(1) != formatted);
            _files[file] = string.Join("\r\n", lines);
        }

        return this;
    }

    public CdaExcerpt RemoveFile(string file)
    {
        Assert.True(_files.Remove(file));
        return this;
    }

    /// <summary>The same assets in another month. The net asset values get other cents, because no fund repeats its own.</summary>
    public CdaExcerpt MoveTo(DateOnly month)
    {
        _month = month;
        return this;
    }

    public byte[] ToZip()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in _files)
            {
                using var writer = new StreamWriter(zip.CreateEntry($"{name}_{_month:yyyyMM}.csv").Open(), Encoding.Latin1);
                writer.Write(_month == OriginalMonth ? content : MoveToMonth(content));
            }
        }

        return stream.ToArray();
    }

    private string MoveToMonth(string content)
    {
        var cents = (((_month.Year - OriginalMonth.Year) * 12) + _month.Month - OriginalMonth.Month) * 0.01m;
        var lines = content.Replace(Date(OriginalMonth), Date(_month), StringComparison.Ordinal).Split("\r\n");
        var netAssetValue = Array.IndexOf(lines[0].Split(';'), "VL_PATRIM_LIQ");
        for (var index = 1; netAssetValue >= 0 && index < lines.Length; index++)
        {
            var fields = lines[index].Split(';');
            if (fields.Length > netAssetValue)
            {
                fields[netAssetValue] = (decimal.Parse(fields[netAssetValue], CultureInfo.InvariantCulture) + cents).ToString(CultureInfo.InvariantCulture);
                lines[index] = string.Join(';', fields);
            }
        }

        return string.Join("\r\n", lines);

        static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
