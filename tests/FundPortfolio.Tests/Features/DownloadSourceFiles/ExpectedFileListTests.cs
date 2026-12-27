using FundPortfolio.Ingestion.Features.DownloadSourceFiles;
using FundPortfolio.Ingestion.Shared.SourceFiles;

namespace FundPortfolio.Tests.Features.DownloadSourceFiles;

public sealed class ExpectedFileListTests
{
    [Fact]
    public void Asks_for_the_closed_months_and_every_yearly_form()
    {
        var files = ExpectedFileList.Build(new DateOnly(2026, 12, 25), new DownloadSourceFilesOptions());

        var portfolios = files.Where(file => file.Kind == SourceFileKind.Portfolios).ToList();
        Assert.Equal("FI/DOC/CDA/DADOS/cda_fi_202611.zip", portfolios[0].RelativePath);
        Assert.Equal("cda_fi_202512.zip", portfolios[^1].FileName);
        Assert.Equal(12, portfolios.Count);
        Assert.Contains(files, file => file.RelativePath == "CIA_ABERTA/CAD/DADOS/cad_cia_aberta.csv");
        Assert.Contains(files, file => file.RelativePath == "CIA_ABERTA/DOC/FCA/DADOS/fca_cia_aberta_2010.zip");
        Assert.Contains(files, file => file.RelativePath == "CIA_ABERTA/DOC/FRE/DADOS/fre_cia_aberta_2026.zip");
        Assert.Equal(12 + 1 + 17 + 9, files.Count);
    }

    [Theory]
    [InlineData("2026-12-01", "202611")]
    [InlineData("2027-01-31", "202612")]
    [InlineData("2027-03-31", "202702")]
    public void The_newest_month_is_the_last_one_that_ended(string today, string expected)
    {
        var files = ExpectedFileList.Build(DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture), new DownloadSourceFilesOptions());

        Assert.Equal(expected, files[0].Period);
    }

    [Fact]
    public void Only_the_newest_month_and_the_forms_of_the_year_may_be_missing()
    {
        var files = ExpectedFileList.Build(new DateOnly(2027, 1, 2), new DownloadSourceFilesOptions());

        Assert.Equal(
            ["cda_fi_202612.zip", "fca_cia_aberta_2027.zip", "fre_cia_aberta_2027.zip"],
            files.Where(file => file.MayBeMissing).Select(file => file.FileName));
    }
}
