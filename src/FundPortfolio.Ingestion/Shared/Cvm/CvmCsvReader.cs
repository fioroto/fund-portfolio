using System.Globalization;
using System.Text;
using CsvHelper;

namespace FundPortfolio.Ingestion.Shared.Cvm;

/// <summary>
/// Reads the CSV files of CVM: Latin-1, semicolons, no quoting, dot as decimal separator.
/// Anything outside that format ends in <see cref="InvalidDataException"/>, so the whole file is refused.
/// </summary>
internal sealed class CvmCsvReader : IDisposable
{
    private const int MaxMalformedLinesPerThousand = 10;

    private static readonly CsvReaderOptions Format = new()
    {
        Encoding = Encoding.Latin1,
        Separator = ';',
        Mode = CsvMode.NoEscape,
    };

    private readonly CsvReader _reader;
    private readonly string _fileName;
    private long _malformedLines;

    private CvmCsvReader(CsvReader reader, string fileName)
    {
        _reader = reader;
        _fileName = fileName;
    }

    public static CvmCsvReader Open(Stream stream, string fileName)
    {
        var reader = new CvmCsvReader(CsvReader.Create(stream, Format), fileName);
        if (reader._reader.Headers.Count > 1)
        {
            return reader;
        }

        reader.Dispose();
        throw new InvalidDataException($"{fileName} is not a CSV file with semicolons.");
    }

    public int ColumnCount => _reader.Headers.Count;

    /// <summary>The position of a column that the file must have.</summary>
    public int Column(string name) =>
        _reader.TryGetFieldIndex(name, out var index)
            ? index
            : throw new InvalidDataException($"{_fileName} does not have the column {name}.");

    /// <summary>
    /// Moves to the next line. A stray line with the wrong number of columns is skipped, because the sum of
    /// weights exposes the fund it belongs to; many of them mean that the format changed.
    /// </summary>
    public bool Read()
    {
        while (_reader.Read())
        {
            if (_reader.FieldCount == _reader.Headers.Count)
            {
                return true;
            }

            _malformedLines++;
        }

        if (_malformedLines * 1000 > _reader.RowNumber * MaxMalformedLinesPerThousand)
        {
            throw new InvalidDataException($"{_fileName} has {_malformedLines} lines with the wrong number of columns.");
        }

        return false;
    }

    /// <summary>The text without spaces around it and with single spaces inside.</summary>
    public string Text(int column)
    {
        var text = _reader.GetString(column);
        return text.AsSpan().ContainsAny(' ', '\t')
            ? string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            : text;
    }

    public string? TextOrNull(int column) => Text(column) is { Length: > 0 } text ? text : null;

    public decimal? Decimal(int column)
    {
        var field = _reader.GetSpan(column).Trim((byte)' ');
        if (field.IsEmpty)
        {
            return null;
        }

        return decimal.TryParse(field, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw Unreadable(column, "a number");
    }

    public DateOnly? Date(int column)
    {
        if (TextOrNull(column) is not { } text)
        {
            return null;
        }

        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value
            : throw Unreadable(column, "a date");
    }

    public void Dispose() => _reader.Dispose();

    private InvalidDataException Unreadable(int column, string expected) =>
        new($"{_fileName}, record {_reader.RowNumber}, column {_reader.Headers[column]}: '{_reader.GetString(column)}' is not {expected}.");
}
