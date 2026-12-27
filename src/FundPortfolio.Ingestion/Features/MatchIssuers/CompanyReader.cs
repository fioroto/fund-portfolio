using System.Globalization;
using System.Text.RegularExpressions;
using FundPortfolio.Ingestion.Shared;
using FundPortfolio.Ingestion.Shared.Cvm;

namespace FundPortfolio.Ingestion.Features.MatchIssuers;

/// <summary>Reads the three kinds of files that CVM publishes about public companies.</summary>
/// <remarks>A file outside the expected format ends in <see cref="InvalidDataException"/>.</remarks>
internal static partial class CompanyReader
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture;
    private const int TimeoutInMilliseconds = 5000;
    private const int IssuerCodeLength = 4;
    private const string HoldingPrefix = "Emp. Adm. Part. - ";

    /// <summary>The sectors that the form writes in one way for holdings and in another for the other companies.</summary>
    private static readonly Dictionary<string, string> SectorsOfHoldings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Const. Civil, Mat. Const. e Decoração"] = "Construção Civil, Mat. Constr. e Decoração",
        ["Máqs., Equip., Veíc. e Peças"] = "Máquinas, Equipamentos, Veículos e Peças",
    };

    /// <summary>The register of companies (<c>cad_cia_aberta.csv</c>): names.</summary>
    public static CompanyFile ReadRegister(Stream content)
    {
        using var reader = CvmCsvReader.Open(content, "cad_cia_aberta.csv");
        var cnpjColumn = reader.Column("CNPJ_CIA");
        var legalNameColumn = reader.Column("DENOM_SOCIAL");
        var tradeNameColumn = reader.Column("DENOM_COMERC");
        var statusColumn = reader.Column("SIT");
        var companies = new Dictionary<Cnpj, Company>();
        while (reader.Read())
        {
            // A company that registered again has a line for each time. The active one is the one that counts.
            if (Cnpj.TryParse(reader.Text(cnpjColumn), out var cnpj) && (!companies.ContainsKey(cnpj) || reader.Text(statusColumn) == "ATIVO"))
            {
                companies[cnpj] = new Company(cnpj, reader.TextOrNull(legalNameColumn), reader.TextOrNull(tradeNameColumn));
            }
        }

        return new CompanyFile { Companies = [.. companies.Values] };
    }

    /// <summary>The registration forms of a year (<c>fca_cia_aberta_2026.zip</c>): sector and codes of the shares.</summary>
    public static CompanyFile ReadRegistrationForms(Stream content)
    {
        using var zip = CvmZip.Open(content);
        return new CompanyFile { Companies = ReadCompanies(zip), Codes = ReadCodes(zip) };
    }

    /// <summary>The reference forms of a year (<c>fre_cia_aberta_2026.zip</c>): debentures of each company.</summary>
    public static CompanyFile ReadReferenceForms(Stream content)
    {
        using var zip = CvmZip.Open(content);
        using var reader = zip.OpenCsv("fre_cia_aberta_outro_valor_mobiliario");
        var cnpjColumn = reader.Column("CNPJ_Companhia");
        var typeColumn = reader.Column("Valor_Mobiliario");
        var identificationColumn = reader.Column("Identificacao_Valor_Mobiliario");
        var issueDateColumn = reader.Column("Data_Emissao");
        var maturityDateColumn = reader.Column("Data_Vencimento");
        var securities = new List<IssuedSecurity>();
        while (reader.Read())
        {
            if (!Cnpj.TryParse(reader.Text(cnpjColumn), out var cnpj))
            {
                continue;
            }

            // Most companies write the code in one of the free texts, never in the same one.
            var texts = Enumerable.Range(0, reader.ColumnCount).Select(column => reader.Text(column).ToUpperInvariant()).ToArray();
            var isDebenture = texts[typeColumn].Contains("DEB", StringComparison.Ordinal);
            securities.Add(new IssuedSecurity(
                cnpj,
                [.. texts.SelectMany(FindDebentureCodes).Distinct(StringComparer.Ordinal)],
                reader.Date(issueDateColumn),
                reader.Date(maturityDateColumn),
                isDebenture ? FindIssueDigits(texts[identificationColumn], texts) : []));
        }

        return new CompanyFile { Securities = securities };
    }

    private static List<Company> ReadCompanies(CvmZip zip)
    {
        using var reader = zip.OpenCsv("fca_cia_aberta_geral");
        var cnpjColumn = reader.Column("CNPJ_Companhia");
        var legalNameColumn = reader.Column("Nome_Empresarial");
        var sectorColumn = reader.Column("Setor_Atividade");
        var companies = new List<Company>();
        while (reader.Read())
        {
            if (Cnpj.TryParse(reader.Text(cnpjColumn), out var cnpj))
            {
                companies.Add(new Company(cnpj, reader.TextOrNull(legalNameColumn), Sector: ReadSector(reader.TextOrNull(sectorColumn))));
            }
        }

        return companies;
    }

    /// <summary>The holding of a bank is in the same sector as the bank.</summary>
    private static string? ReadSector(string? text)
    {
        if (text?.StartsWith(HoldingPrefix, StringComparison.OrdinalIgnoreCase) != true)
        {
            return text;
        }

        var sector = text[HoldingPrefix.Length..];
        return SectorsOfHoldings.GetValueOrDefault(sector, sector);
    }

    private static List<(string IssuerCode, Cnpj Cnpj)> ReadCodes(CvmZip zip)
    {
        using var reader = zip.OpenCsv("fca_cia_aberta_valor_mobiliario");
        var cnpjColumn = reader.Column("CNPJ_Companhia");
        var codeColumn = reader.Column("Codigo_Negociacao");
        var codes = new List<(string, Cnpj)>();
        while (reader.Read())
        {
            if (Cnpj.TryParse(reader.Text(cnpjColumn), out var cnpj))
            {
                var text = reader.Text(codeColumn).ToUpperInvariant();
                codes.AddRange(ShareCode().Matches(text).Select(match => (match.Groups["issuer"].Value, cnpj)));
                codes.AddRange(FindDebentureCodes(text).Select(code => (code[..IssuerCodeLength], cnpj)));
            }
        }

        return codes;
    }

    private static IEnumerable<string> FindDebentureCodes(string text) => DebentureCode().Matches(text).Select(match => match.Value);

    /// <summary>"15ª Emissão" gives 5. When the name of the security does not say it, the first mention in the other texts does.</summary>
    private static int[] FindIssueDigits(string identification, string[] texts)
    {
        var numbers = IssueNumber().Matches(identification).ToList();
        if (numbers.Count == 0)
        {
            numbers = texts.Select(text => IssueNumber().Match(text)).Where(match => match.Success).Take(1).ToList();
        }

        return [.. numbers.Select(match => int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture) % 10).Distinct()];
    }

    /// <summary>RENT3, or only RENT.</summary>
    [GeneratedRegex("(?<![A-Z0-9])(?<issuer>[A-Z][A-Z0-9]{3})([0-9]{1,2})?(?![A-Z0-9])", Options, TimeoutInMilliseconds)]
    private static partial Regex ShareCode();

    /// <summary>RENTA5, PFOR16.</summary>
    [GeneratedRegex("(?<![A-Z0-9])[A-Z][A-Z0-9]{3}[A-Z0-9][0-9](?![A-Z0-9])", Options, TimeoutInMilliseconds)]
    private static partial Regex DebentureCode();

    /// <summary>"6ª (SEXTA) EMISSÃO", "6A. EMISSAO", "06 EMISSÃO".</summary>
    [GeneratedRegex(@"(?<number>[0-9]{1,2})\s*[ªº°A.]*\s*(\([^)]*\)\s*)?EMISS", Options, TimeoutInMilliseconds)]
    private static partial Regex IssueNumber();
}
