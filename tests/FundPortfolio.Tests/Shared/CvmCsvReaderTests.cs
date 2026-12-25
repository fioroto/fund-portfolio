using System.Text;
using FundPortfolio.Ingestion.Shared.Cvm;

namespace FundPortfolio.Tests.Shared;

public sealed class CvmCsvReaderTests
{
    [Fact]
    public void Reads_the_format_that_cvm_publishes()
    {
        using var reader = Open(
            "DENOM_SOCIAL;VL_MERC_POS_FINAL;DT_VENC",
            "AÇÕES  \"PETROBRAS\" ;-1234.56;2028-09-01",
            "FUNDO SEM VALOR;;");

        Assert.True(reader.Read());
        Assert.Equal("AÇÕES \"PETROBRAS\"", reader.Text(reader.Column("DENOM_SOCIAL")));
        Assert.Equal(-1234.56m, reader.Decimal(reader.Column("VL_MERC_POS_FINAL")));
        Assert.Equal(new DateOnly(2028, 9, 1), reader.Date(reader.Column("DT_VENC")));

        Assert.True(reader.Read());
        Assert.Null(reader.Decimal(reader.Column("VL_MERC_POS_FINAL")));
        Assert.Null(reader.Date(reader.Column("DT_VENC")));
        Assert.Null(reader.TextOrNull(reader.Column("DT_VENC")));
        Assert.False(reader.Read());
    }

    [Fact]
    public void Refuses_a_file_without_an_expected_column()
    {
        using var reader = Open("DENOM_SOCIAL;VL_MERC", "FUNDO;1");

        var exception = Assert.Throws<InvalidDataException>(() => reader.Column("VL_MERC_POS_FINAL"));
        Assert.Contains("VL_MERC_POS_FINAL", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_web_page_in_place_of_the_file() =>
        Assert.Throws<InvalidDataException>(() => Open("<!DOCTYPE html>", "<html><body>Em manutenção</body></html>"));

    [Theory]
    [InlineData("1.234,56", "2028-09-01")]
    [InlineData("1234.56", "01/09/2028")]
    public void Refuses_a_number_or_a_date_in_another_format(string number, string date)
    {
        using var reader = Open("VL;DT", $"{number};{date}");
        reader.Read();

        Assert.Throws<InvalidDataException>(() => (reader.Decimal(0), reader.Date(1)));
    }

    [Fact]
    public void Skips_a_stray_broken_line()
    {
        var lines = Enumerable.Range(1, 500).Select(number => $"{number};x").Append("broken;line;here").Append("501;x");
        using var reader = Open(["VL;DS", .. lines]);

        var sum = 0m;
        while (reader.Read())
        {
            sum += reader.Decimal(0)!.Value;
        }

        Assert.Equal(501 * 502 / 2, sum);
    }

    [Fact]
    public void Refuses_a_file_with_many_broken_lines()
    {
        using var reader = Open("VL;DS", "1;x", "2;x;y", "3;x");

        Assert.Throws<InvalidDataException>(() =>
        {
            while (reader.Read())
            {
                // Only the end of the file tells how many lines are broken.
            }
        });
    }

    private static CvmCsvReader Open(params string[] lines) =>
        CvmCsvReader.Open(new MemoryStream(Encoding.Latin1.GetBytes(string.Join("\r\n", lines))), "test.csv");
}
