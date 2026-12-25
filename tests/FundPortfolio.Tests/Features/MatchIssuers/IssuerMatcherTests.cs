using FundPortfolio.Ingestion.Features.MatchIssuers;
using FundPortfolio.Ingestion.Shared;
using FundPortfolio.Tests.Support;

namespace FundPortfolio.Tests.Features.MatchIssuers;

public sealed class IssuerMatcherTests
{
    private static readonly DateOnly IssueDate = new(2025, 7, 15);
    private static readonly DateOnly MaturityDate = new(2030, 7, 15);

    [Fact]
    public void Finds_the_companies_of_the_real_excerpt()
    {
        var issuers = IssuerMatcher.Match(
            [
                CompanyReader.ReadRegister(new MemoryStream(CompanyExcerpt.Register())),
                CompanyReader.ReadRegistrationForms(new MemoryStream(CompanyExcerpt.RegistrationForms())),
                CompanyReader.ReadReferenceForms(new MemoryStream(CompanyExcerpt.ReferenceForms())),
            ],
            new HeldSecurities(
                [
                    new HeldDebenture("RENTA5", new DateOnly(2023, 8, 11), new DateOnly(2033, 8, 11)),
                    new HeldDebenture("CVRDA6", new DateOnly(1997, 7, 8), null),
                    new HeldDebenture("PFOR16", IssueDate, MaturityDate),
                    new HeldDebenture("PFOR26", IssueDate, new DateOnly(2032, 7, 15)),
                    new HeldDebenture("BTGH18", new DateOnly(2024, 12, 10), new DateOnly(2029, 12, 10)),
                ],
                [new HeldShare("BPAC", Cnpj.Parse("30306294000145"), 8)]))
            .ToDictionary(issuer => issuer.IssuerCode, issuer => (issuer.Company.LegalName, issuer.Company.TradeName, issuer.MatchSource), StringComparer.Ordinal);

        // By the code of the share, by the code of the debenture, by what the ETFs write, and by the terms.
        Assert.Equal(("Localiza Rent a Car S.A.", "LOCALIZA RENT A CAR", MatchSource.Declared), issuers["RENT"]);
        Assert.Equal(("VALE S.A.", "VALE", MatchSource.Declared), issuers["CVRD"]);
        Assert.Equal(("BCO BTG PACTUAL S.A.", "BANCO UBS PACTUAL S/A", MatchSource.Declared), issuers["BPAC"]);
        Assert.Equal(("PRIO Forte S.A.", "PRIO FORTE S.A.", MatchSource.Matched), issuers["PFOR"]);
        Assert.DoesNotContain("BTGH", issuers.Keys);
    }

    [Fact]
    public void The_newest_file_wins()
    {
        var older = new CompanyFile { Companies = [new Company(Id(1), "OLD NAME", "TRADE", "Bancos")], Codes = [("ABCD", Id(2)), ("EFGH", Id(1))] };
        var newer = new CompanyFile { Companies = [new Company(Id(1), "NEW NAME")], Codes = [("ABCD", Id(1))] };

        var issuers = IssuerMatcher.Match([older, newer], new HeldSecurities([], []));

        Assert.Equal(new Company(Id(1), "NEW NAME", "TRADE", "Bancos"), issuers.Single(issuer => issuer.IssuerCode == "ABCD").Company);
    }

    [Fact]
    public void What_the_funds_write_only_fills_what_the_company_did_not_declare()
    {
        var file = new CompanyFile
        {
            Companies = [new Company(Id(1), "CYRELA"), new Company(Id(2), "URANET"), new Company(Id(3), "MARFRIG")],
            Codes = [("CYRE", Id(1))],
        };

        var issuers = IssuerMatcher.Match([file], new HeldSecurities([], [new("CYRE", Id(2), 17), new("MBRF", Id(2), 1), new("MBRF", Id(3), 9), new("MELI", Id(9), 5)]));

        // Nobody registered the CNPJ that a fund wrote for MELI.
        Assert.Equal([("CYRE", Id(1)), ("MBRF", Id(3))], issuers.Select(issuer => (issuer.IssuerCode, issuer.Company.Cnpj)));
    }

    [Fact]
    public void A_code_in_a_free_text_counts_only_when_some_fund_holds_that_debenture()
    {
        var file = new CompanyFile { Securities = [new IssuedSecurity(Id(1), ["CVRDA6", "PLANO2"], null, null, [])] };

        var issuers = IssuerMatcher.Match([file], new HeldSecurities([new HeldDebenture("CVRDB6", null, null), new HeldDebenture("CVRDA6", null, null)], []));

        Assert.Equal(["CVRD"], issuers.Select(issuer => issuer.IssuerCode));
    }

    [Theory]
    [InlineData("PFOR16", "PRIO FORTE S.A.", true)]
    [InlineData("AALM11", "AURA ALMAS MINERAÇÃO S.A.", true)]
    [InlineData("TSSA11", "TRAVESSIA SECURITIZADORA S.A", true)]
    [InlineData("COLN11", "RODOVIAS DAS COLINAS S.A.", true)]
    [InlineData("SNGO11", "SANEAMENTO DE GOIAS SA", true)]
    [InlineData("PFOR16", "FORTE PRIO S.A.", false)]
    [InlineData("PFOR16", "PRIO S.A.", false)]
    [InlineData("PFOR16", "ENERGISA S.A.", false)]
    [InlineData("PFOR16", null, false)]
    public void The_letters_of_the_code_must_appear_in_order_in_the_name(string code, string? company, bool expected)
    {
        var digit = code[^1] - '0';

        var issuers = MatchTerms([(1, company, IssueDate, MaturityDate, digit)], new HeldDebenture(code, IssueDate, MaturityDate));

        Assert.Equal(expected, issuers.Count == 1);
    }

    [Fact]
    public void Issue_date_maturity_and_number_must_all_agree()
    {
        var debenture = new HeldDebenture("PFOR16", IssueDate, MaturityDate);

        Assert.Single(MatchTerms([(1, "PRIO FORTE", IssueDate, MaturityDate, 6)], debenture));
        Assert.Empty(MatchTerms([(1, "PRIO FORTE", IssueDate, MaturityDate, 5)], debenture));
        Assert.Empty(MatchTerms([(1, "PRIO FORTE", IssueDate, MaturityDate.AddDays(1), 6)], debenture));
        Assert.Empty(MatchTerms([(1, "PRIO FORTE", IssueDate.AddDays(1), MaturityDate, 6)], debenture));
        Assert.Empty(MatchTerms([(1, "PRIO FORTE", IssueDate, MaturityDate, 6)], debenture with { MaturityDate = null }));
    }

    [Fact]
    public void Two_companies_that_fit_equally_well_give_no_name()
    {
        (int, string?, DateOnly, DateOnly, int)[] terms = [(1, "ENERGISA PARAIBA", IssueDate, MaturityDate, 1), (2, "ENERGISA PARANA", IssueDate, MaturityDate, 1)];

        Assert.Empty(MatchTerms(terms, new HeldDebenture("ENPA11", IssueDate, MaturityDate)));

        // A second debenture that only one of them issued decides.
        var second = IssueDate.AddYears(-1);
        Assert.Equal([Id(2)], MatchTerms(
            [.. terms, (2, "ENERGISA PARANA", second, MaturityDate, 2)],
            new HeldDebenture("ENPA11", IssueDate, MaturityDate),
            new HeldDebenture("ENPA12", second, MaturityDate)).Select(issuer => issuer.Company.Cnpj));
    }

    [Fact]
    public void A_company_with_a_code_of_its_own_does_not_get_another()
    {
        // CERO would come out as Cemig Distribuição, which already has CMGD.
        var file = new CompanyFile
        {
            Companies = [new Company(Id(1), "CEMIG DISTRIBUIÇÃO ENERGIA RODOVIAS OESTE")],
            Codes = [("CMGD", Id(1))],
            Securities = [new IssuedSecurity(Id(1), [], IssueDate, MaturityDate, [1])],
        };
        var held = new HeldSecurities([new HeldDebenture("CERO11", IssueDate, MaturityDate), new HeldDebenture("CMGD11", IssueDate, MaturityDate)], []);

        Assert.Equal(["CMGD"], IssuerMatcher.Match([file], held).Select(issuer => issuer.IssuerCode));
    }

    [Fact]
    public void Two_codes_for_the_same_company_leave_only_the_one_with_more_matches()
    {
        var later = IssueDate.AddMonths(1);
        (int, string?, DateOnly, DateOnly, int)[] terms = [(1, "TRAVESSIA SECURITIZADORA", IssueDate, MaturityDate, 1), (1, "TRAVESSIA SECURITIZADORA", later, MaturityDate, 2)];
        HeldDebenture[] tie = [new("TSCR11", IssueDate, MaturityDate), new("TRSE11", IssueDate, MaturityDate)];

        Assert.Empty(MatchTerms(terms, tie));
        Assert.Equal(["TSCR"], MatchTerms(terms, [.. tie, new HeldDebenture("TSCR12", later, MaturityDate)]).Select(issuer => issuer.IssuerCode));
    }

    private static IReadOnlyList<Issuer> MatchTerms(
        (int Company, string? Name, DateOnly IssueDate, DateOnly MaturityDate, int IssueDigit)[] terms, params HeldDebenture[] debentures)
    {
        var file = new CompanyFile
        {
            Companies = [.. terms.Select(item => new Company(Id(item.Company), item.Name)).Distinct()],
            Securities = [.. terms.Select(item => new IssuedSecurity(Id(item.Company), [], item.IssueDate, item.MaturityDate, [item.IssueDigit]))],
        };
        return IssuerMatcher.Match([file], new HeldSecurities(debentures, []));
    }

    private static Cnpj Id(int number) => Cnpj.Parse($"{number:D14}");
}
