using System.Globalization;
using FundPortfolio.Ingestion.Shared.SourceFiles;

namespace FundPortfolio.Ingestion.Features.DownloadSourceFiles;

/// <summary>Knows which files CVM should have on a given day.</summary>
internal static class ExpectedFileList
{
    public static IReadOnlyList<ExpectedFile> Build(DateOnly today, DownloadSourceFilesOptions options) =>
    [
        .. Enumerable.Range(1, options.MonthsToKeepUpToDate).Select(age => Portfolios(today.AddMonths(-age), isNewest: age == 1)),
        new(SourceFileKind.CompanyRegister, "CIA_ABERTA/CAD/DADOS/cad_cia_aberta.csv", Period: string.Empty, MayBeMissing: false),
        .. YearlyForms(SourceFileKind.CompanyForm, "FCA", options.FirstCompanyFormYear, today.Year),
        .. YearlyForms(SourceFileKind.ReferenceForm, "FRE", options.FirstReferenceFormYear, today.Year),
    ];

    private static ExpectedFile Portfolios(DateOnly month, bool isNewest)
    {
        var period = month.ToString("yyyyMM", CultureInfo.InvariantCulture);
        return new ExpectedFile(SourceFileKind.Portfolios, $"FI/DOC/CDA/DADOS/cda_fi_{period}.zip", period, MayBeMissing: isNewest);
    }

    private static IEnumerable<ExpectedFile> YearlyForms(SourceFileKind kind, string form, int firstYear, int currentYear) =>
        Enumerable.Range(firstYear, Math.Max(0, currentYear - firstYear + 1)).Select(year => new ExpectedFile(
            kind,
            $"CIA_ABERTA/DOC/{form}/DADOS/{form.ToLowerInvariant()}_cia_aberta_{year}.zip",
            year.ToString(CultureInfo.InvariantCulture),
            MayBeMissing: year == currentYear));
}
