using System.Globalization;
using FundPortfolio.Ingestion.Shared;
using FundPortfolio.Ingestion.Shared.Cvm;

namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>
/// The monthly zip of CVM: twelve CSV files with different columns. Knows their layout and gives every line in
/// the same format. A file or column that is missing refuses the whole zip.
/// </summary>
internal sealed class CdaArchive : IDisposable
{
    private const string EtfClass = "FIIM";
    private const string FundColumn = "CNPJ_FUNDO_CLASSE";
    private const string ClosedFunds = "cda_fie";
    private const string OpenFunds = "cda_fi_PL";
    private const string HiddenClosedFunds = "cda_fie_CONFID";

    private static readonly string[] HiddenFiles = [HiddenClosedFunds, "cda_fi_CONFID"];

    private static readonly CdaLayout[] Layouts =
    [
        // ETFs, and the few FIDCs that deliver here, in a single file for every type of asset.
        new(ClosedFunds)
        {
            Codes = ["CD_ATIVO", "CD_SELIC"],
            Description = "DS_ATIVO",
            IssuerCnpj = "CPF_CNPJ_EMISSOR",
            IssuerName = "EMISSOR",
            StartDate = "DT_INI_VIGENCIA",
            MaturityDate = "DT_VENC",
            Country = "PAIS",
        },

        // The other funds, with one file for each group of assets.
        new("cda_fi_BLC_1") { Codes = ["CD_SELIC"], Description = "TP_TITPUB", Isin = "CD_ISIN", MaturityDate = "DT_VENC" },
        new("cda_fi_BLC_2") { IssuerCnpj = "CNPJ_FUNDO_CLASSE_COTA", IssuerName = "NM_FUNDO_CLASSE_SUBCLASSE_COTA" },
        new("cda_fi_BLC_3") { Codes = ["CD_SWAP"], Description = "DS_SWAP", DescribesAssets = false },
        new("cda_fi_BLC_4")
        {
            Codes = ["CD_ATIVO"],
            Description = "DS_ATIVO",
            Isin = "CD_ISIN",
            StartDate = "DT_INI_VIGENCIA",
            MaturityDate = "DT_FIM_VIGENCIA",
        },
        new("cda_fi_BLC_5")
        {
            IssuerCnpj = "CNPJ_EMISSOR",
            IssuerName = "EMISSOR",
            MaturityDate = "DT_VENC",
            HasRates = true,
            DescribesAssets = false,
        },
        new("cda_fi_BLC_6")
        {
            IssuerCnpj = "CPF_CNPJ_EMISSOR",
            IssuerName = "EMISSOR",
            MaturityDate = "DT_VENC",
            HasRates = true,
            DescribesAssets = false,
        },
        new("cda_fi_BLC_7") { Codes = ["CD_ATIVO_BV_MERC"], IssuerName = "EMISSOR", MaturityDate = "DT_VENC", Country = "PAIS" },

        // Everything else, such as what was lent: often the only lines with both the code and the CNPJ of an ETF.
        new("cda_fi_BLC_8") { Description = "DS_ATIVO", IssuerCnpj = "CPF_CNPJ_EMISSOR", IssuerName = "EMISSOR" },
    ];

    private readonly CvmZip _zip;

    private CdaArchive(CvmZip zip, DateOnly referenceDate, IReadOnlyDictionary<Cnpj, CdaFund> funds)
    {
        _zip = zip;
        ReferenceDate = referenceDate;
        Funds = funds;
    }

    /// <summary>The last day of the month.</summary>
    public DateOnly ReferenceDate { get; }

    /// <summary>Every fund that delivered, with its net asset value.</summary>
    public IReadOnlyDictionary<Cnpj, CdaFund> Funds { get; }

    /// <param name="content">The zip.</param>
    /// <param name="period">The month that it must cover, as <c>202611</c>.</param>
    public static CdaArchive Open(Stream content, string period)
    {
        var zip = CvmZip.Open(content);
        try
        {
            var funds = new Dictionary<Cnpj, CdaFund>();
            var dates = new HashSet<DateOnly>();
            foreach (var file in new[] { OpenFunds, ClosedFunds })
            {
                ReadFunds(zip, file, funds, dates);
            }

            ReadFundsThatHideEverything(zip, funds);
            return dates.Count == 1 && dates.Single().ToString("yyyyMM", CultureInfo.InvariantCulture) == period
                ? new CdaArchive(zip, dates.Single(), funds)
                : throw new InvalidDataException($"The file should have only {period}, and has {string.Join(", ", dates.Order())}.");
        }
        catch
        {
            zip.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Every line of the given funds, and also the lines of the other funds that help to describe an asset. An ETF
    /// only gives the code of a share, for instance: the ISIN and the short name come from the other funds.
    /// </summary>
    public IEnumerable<CdaLine> ReadLines(IReadOnlySet<Cnpj> funds) =>
        Layouts.SelectMany(layout => ReadLines(layout, layout.DescribesAssets ? null : funds));

    /// <summary>Which funds each fund invests in.</summary>
    public IEnumerable<(Cnpj Fund, Cnpj HeldFund)> ReadHeldFunds() =>
        Layouts.Where(layout => layout.Name is ClosedFunds or "cda_fi_BLC_2")
            .SelectMany(layout => ReadLines(layout, funds: null))
            .Where(line => line is { Application: Application.FundQuota, IssuerCnpj: not null })
            .Select(line => (line.Fund, line.IssuerCnpj!.Value));

    /// <summary>What managers hide. CVM leaves these files out when nothing is hidden any more.</summary>
    public IEnumerable<CdaHiddenLine> ReadHiddenLines(IReadOnlySet<Cnpj> funds)
    {
        foreach (var name in HiddenFiles)
        {
            using var reader = _zip.TryOpenCsv(name);
            if (reader is null)
            {
                continue;
            }

            var fundColumn = reader.Column(FundColumn);
            var applicationColumn = reader.Column("TP_APLIC");
            var valueColumn = reader.Column("VL_MERC_POS_FINAL");
            var dateColumn = reader.Column("DT_CONFID_APLIC");
            while (reader.Read())
            {
                if (Cnpj.TryParse(reader.Text(fundColumn), out var fund) && funds.Contains(fund))
                {
                    yield return new CdaHiddenLine(
                        fund,
                        ApplicationRules.Parse(reader.Text(applicationColumn)),
                        reader.Decimal(valueColumn) ?? 0,
                        reader.Date(dateColumn));
                }
            }
        }
    }

    public void Dispose() => _zip.Dispose();

    private static void ReadFunds(CvmZip zip, string file, Dictionary<Cnpj, CdaFund> funds, HashSet<DateOnly> dates)
    {
        using var reader = zip.OpenCsv(file);
        var typeColumn = reader.Column("TP_FUNDO_CLASSE");
        var fundColumn = reader.Column(FundColumn);
        var nameColumn = reader.Column("DENOM_SOCIAL");
        var dateColumn = reader.Column("DT_COMPTC");
        var netAssetValueColumn = reader.Column("VL_PATRIM_LIQ");
        while (reader.Read())
        {
            if (!Cnpj.TryParse(reader.Text(fundColumn), out var cnpj) || funds.ContainsKey(cnpj))
            {
                continue;
            }

            if (reader.Date(dateColumn) is { } date)
            {
                dates.Add(date);
            }

            funds.Add(cnpj, new CdaFund(
                cnpj,
                reader.Text(nameColumn),
                reader.Decimal(netAssetValueColumn) ?? 0,
                IsEtf(reader.Text(typeColumn))));
        }
    }

    /// <summary>
    /// An ETF or FIDC that hides everything is only in the file of hidden positions, which does not give the net asset
    /// value: what is hidden adds up to it. The other funds are always in the file of net asset values.
    /// </summary>
    private static void ReadFundsThatHideEverything(CvmZip zip, Dictionary<Cnpj, CdaFund> funds)
    {
        using var reader = zip.TryOpenCsv(HiddenClosedFunds);
        if (reader is null)
        {
            return;
        }

        var typeColumn = reader.Column("TP_FUNDO_CLASSE");
        var fundColumn = reader.Column(FundColumn);
        var nameColumn = reader.Column("DENOM_SOCIAL");
        var applicationColumn = reader.Column("TP_APLIC");
        var valueColumn = reader.Column("VL_MERC_POS_FINAL");
        var hiddenFunds = new Dictionary<Cnpj, CdaFund>();
        while (reader.Read())
        {
            if (!Cnpj.TryParse(reader.Text(fundColumn), out var cnpj) || funds.ContainsKey(cnpj))
            {
                continue;
            }

            // Futures and swaps stay out: nothing here tells the day's adjustment from the value of the contract.
            var application = ApplicationRules.Parse(reader.Text(applicationColumn));
            var value = application.IsFuture() || application.IsSwap() ? 0 : application.Signed(reader.Decimal(valueColumn) ?? 0);
            var fund = hiddenFunds.GetValueOrDefault(cnpj)
                ?? new CdaFund(cnpj, reader.Text(nameColumn), NetAssetValue: 0, IsEtf(reader.Text(typeColumn)));
            hiddenFunds[cnpj] = fund with { NetAssetValue = fund.NetAssetValue + value };
        }

        foreach (var (cnpj, fund) in hiddenFunds)
        {
            funds.Add(cnpj, fund);
        }
    }

    private static bool IsEtf(string fundType) => fundType.Contains(EtfClass, StringComparison.Ordinal);

    private IEnumerable<CdaLine> ReadLines(CdaLayout layout, IReadOnlySet<Cnpj>? funds)
    {
        using var reader = _zip.OpenCsv(layout.Name);
        var fundColumn = reader.Column(FundColumn);
        var applicationColumn = reader.Column("TP_APLIC");
        var securityTypeColumn = reader.Column("TP_ATIVO");
        var quantityColumn = reader.Column("QT_POS_FINAL");
        var valueColumn = reader.Column("VL_MERC_POS_FINAL");
        var codeColumns = layout.Codes.Select(reader.Column).ToArray();
        var descriptionColumn = Find(layout.Description);
        var isinColumn = Find(layout.Isin);
        var issuerCnpjColumn = Find(layout.IssuerCnpj);
        var issuerNameColumn = Find(layout.IssuerName);
        var startDateColumn = Find(layout.StartDate);
        var maturityDateColumn = Find(layout.MaturityDate);
        var countryColumn = Find(layout.Country);
        var indexColumn = Find(layout.HasRates ? "CD_INDEXADOR_POSFX" : null);
        var indexPercentageColumn = Find(layout.HasRates ? "PR_INDEXADOR_POSFX" : null);
        var spreadColumn = Find(layout.HasRates ? "PR_CUPOM_POSFX" : null);
        var fixedRateColumn = Find(layout.HasRates ? "PR_TAXA_PREFX" : null);

        while (reader.Read())
        {
            if (!Cnpj.TryParse(reader.Text(fundColumn), out var fund) || funds?.Contains(fund) == false)
            {
                continue;
            }

            yield return new CdaLine
            {
                Fund = fund,
                Application = ApplicationRules.Parse(reader.Text(applicationColumn)),
                SecurityType = reader.Text(securityTypeColumn),
                Quantity = reader.Decimal(quantityColumn),
                MarketValue = reader.Decimal(valueColumn) ?? 0,
                Code = codeColumns.Select(reader.TextOrNull).FirstOrDefault(code => code is not null)?.ToUpperInvariant(),
                Description = Text(descriptionColumn),
                Isin = Text(isinColumn),
                IssuerCnpj = Cnpj.ParseOrNull(Text(issuerCnpjColumn)),
                IssuerName = Text(issuerNameColumn),
                StartDate = Date(startDateColumn),
                MaturityDate = Date(maturityDateColumn),
                IndexCode = Text(indexColumn),
                IndexPercentage = Decimal(indexPercentageColumn),
                Spread = Decimal(spreadColumn),
                FixedRate = Decimal(fixedRateColumn),
                Country = Text(countryColumn),
            };
        }

        int? Find(string? column) => column is null ? null : reader.Column(column);
        string? Text(int? column) => column is { } index ? reader.TextOrNull(index) : null;
        DateOnly? Date(int? column) => column is { } index ? reader.Date(index) : null;
        decimal? Decimal(int? column) => column is { } index ? reader.Decimal(index) : null;
    }

    /// <summary>Which columns of a file hold each piece of information.</summary>
    private sealed record CdaLayout(string Name)
    {
        /// <summary>The first column with a value gives the code.</summary>
        public string[] Codes { get; init; } = [];

        public string? Description { get; init; }

        public string? Isin { get; init; }

        public string? IssuerCnpj { get; init; }

        public string? IssuerName { get; init; }

        public string? StartDate { get; init; }

        public string? MaturityDate { get; init; }

        public string? Country { get; init; }

        public bool HasRates { get; init; }

        /// <summary>Whether the lines of funds that nobody follows still help to describe an asset.</summary>
        public bool DescribesAssets { get; init; } = true;
    }
}
