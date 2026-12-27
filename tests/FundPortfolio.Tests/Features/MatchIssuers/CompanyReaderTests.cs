using System.Text;
using FundPortfolio.Ingestion.Features.MatchIssuers;
using FundPortfolio.Ingestion.Shared;
using FundPortfolio.Tests.Support;

namespace FundPortfolio.Tests.Features.MatchIssuers;

public sealed class CompanyReaderTests
{
    private static readonly Cnpj Itausa = Cnpj.Parse("61532644000115");
    private static readonly Cnpj RaiaDrogasil = Cnpj.Parse("61585865000151");
    private static readonly Cnpj Vale = Cnpj.Parse("33592510000154");
    private static readonly Cnpj PrioForte = Cnpj.Parse("08926302000105");

    [Fact]
    public void Reads_the_names_of_the_register()
    {
        var companies = CompanyReader.ReadRegister(new MemoryStream(CompanyExcerpt.Register())).Companies;

        Assert.Equal(new Company(RaiaDrogasil, "RAIA DROGASIL S.A.", "DROGASIL SA"), companies.Single(company => company.Cnpj == RaiaDrogasil));
    }

    [Theory]
    [InlineData("ATIVO", "CANCELADA", "FIRST")]
    [InlineData("CANCELADA", "ATIVO", "SECOND")]
    [InlineData("CANCELADA", "CANCELADA", "FIRST")]
    public void The_active_registration_wins(string firstStatus, string secondStatus, string expected)
    {
        var file = $"CNPJ_CIA;DENOM_SOCIAL;DENOM_COMERC;SIT\r\n08.926.302/0001-05;FIRST;;{firstStatus}\r\n08.926.302/0001-05;SECOND;;{secondStatus}\r\n";

        var companies = CompanyReader.ReadRegister(new MemoryStream(Encoding.Latin1.GetBytes(file))).Companies;

        Assert.Equal([expected], companies.Select(company => company.LegalName));
    }

    [Fact]
    public void Reads_the_codes_of_the_shares()
    {
        var file = CompanyReader.ReadRegistrationForms(new MemoryStream(CompanyExcerpt.RegistrationForms()));

        Assert.Contains(("ITSA", Itausa), file.Codes);
        Assert.DoesNotContain(file.Codes, code => code.IssuerCode.All(char.IsAsciiDigit));
    }

    // CVM writes "Emp. Adm. Part. - Máqs., Equip., Veíc. e Peças" for WEG and the full name for Embraer.
    [Theory]
    [InlineData("ITAÚSA S.A.", "Intermediação Financeira")]
    [InlineData("EMBRAER S.A.", "Máquinas, Equipamentos, Veículos e Peças")]
    [InlineData("WEG S.A.", "Máquinas, Equipamentos, Veículos e Peças")]
    [InlineData("CONSTRUTORA TENDA S.A.", "Construção Civil, Mat. Constr. e Decoração")]
    [InlineData("MULTIPLAN - EMPREEND IMOBILIARIOS S.A.", "Construção Civil, Mat. Constr. e Decoração")]
    public void A_holding_is_in_the_sector_of_the_companies_that_it_holds(string legalName, string sector)
    {
        var companies = CompanyReader.ReadRegistrationForms(new MemoryStream(CompanyExcerpt.RegistrationForms())).Companies;

        Assert.Equal(sector, companies.Single(company => company.LegalName == legalName).Sector);
    }

    [Fact]
    public void Finds_the_code_of_a_debenture_in_the_free_texts()
    {
        var security = Securities().Single(security => security.Cnpj == Vale);

        Assert.Equal(["CVRDA6"], security.Codes);
        Assert.Equal((new DateOnly(1997, 7, 8), 6), (security.IssueDate, Assert.Single(security.IssueDigits)));
    }

    [Fact]
    public void Reads_the_terms_of_a_debenture_without_a_code()
    {
        var securities = Securities().Where(security => security.Cnpj == PrioForte).ToList();

        Assert.Equal(
            [(new DateOnly(2025, 7, 15), new DateOnly(2030, 7, 15), 6), (new DateOnly(2025, 7, 15), new DateOnly(2032, 7, 15), 6)],
            securities.Select(security => (security.IssueDate!.Value, security.MaturityDate!.Value, Assert.Single(security.IssueDigits))));
    }

    [Theory]
    [InlineData("25ª emissão da Localiza Rent a Car S.A.", "", new[] { 5 })]
    [InlineData("6A. (SEXTA) EMISSÃO", "", new[] { 6 })]
    [InlineData("11 EMISSAO", "", new[] { 1 })]
    [InlineData("1ª e 2ª séries", "10ª Emissão, depois da 9ª Emissão", new[] { 0 })]
    [InlineData("RENTA5", "", new int[0])]
    public void Finds_the_number_of_the_issue(string identification, string otherText, int[] expected)
    {
        var security = CompanyReader.ReadReferenceForms(ReferenceForms("Debêntures", identification, otherText)).Securities.Single();

        Assert.Equal(expected, security.IssueDigits);
    }

    [Fact]
    public void Only_debentures_have_the_number_of_the_issue() =>
        Assert.Empty(CompanyReader.ReadReferenceForms(ReferenceForms("Notas Comerciais", "1ª emissão", string.Empty)).Securities.Single().IssueDigits);

    [Fact]
    public void Refuses_a_file_in_another_format()
    {
        Assert.Throws<InvalidDataException>(() => CompanyReader.ReadRegister(new MemoryStream(CompanyExcerpt.RegistrationForms())));
        Assert.Throws<InvalidDataException>(() => CompanyReader.ReadRegistrationForms(new MemoryStream(CompanyExcerpt.ReferenceForms())));
        Assert.Throws<InvalidDataException>(() => CompanyReader.ReadReferenceForms(new MemoryStream(CompanyExcerpt.ReferenceForms("Data_Emissao", "Emissao"))));
    }

    private static IReadOnlyList<IssuedSecurity> Securities() =>
        CompanyReader.ReadReferenceForms(new MemoryStream(CompanyExcerpt.ReferenceForms())).Securities;

    private static MemoryStream ReferenceForms(string type, string identification, string otherText)
    {
        var stream = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry("fre_cia_aberta_outro_valor_mobiliario_2026.csv").Open(), Encoding.Latin1);
            writer.Write("CNPJ_Companhia;Valor_Mobiliario;Identificacao_Valor_Mobiliario;Data_Emissao;Data_Vencimento;Outras_Caracteristicas_Relevantes\r\n");
            writer.Write($"16.670.085/0001-55;{type};{identification};2023-08-11;2033-08-11;{otherText}\r\n");
        }

        stream.Position = 0;
        return stream;
    }
}
