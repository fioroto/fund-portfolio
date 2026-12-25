using System.Globalization;
using System.Text;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.MatchIssuers;

/// <summary>
/// Finds the company behind the first four letters of a code. Most codes are declared by the company itself. For
/// the other debentures, looks for the only company with an issue on the same dates.
/// </summary>
internal static class IssuerMatcher
{
    private const int IssuerCodeLength = 4;

    /// <summary>Words that say what a company is, and are not part of the abbreviation in its code.</summary>
    private static readonly HashSet<string> GenericWords = new(StringComparer.Ordinal)
    {
        "CIA", "COMPANHIA", "CONC", "CONCESSIONARIA", "RODOVIAS", "RODOVIA", "SIST", "SISTEMA", "BANCO", "BCO", "EMPRESA", "GRUPO",
        "CENTRAIS", "USINA", "USINAS", "CENTRO", "SOCIEDADE", "DAS", "DOS", "DE", "DO", "DA", "E", "AUTOPISTA",
    };

    /// <param name="files">From the oldest to the newest: the newest wins.</param>
    /// <param name="held">What the funds declare.</param>
    public static IReadOnlyList<Issuer> Match(IReadOnlyList<CompanyFile> files, HeldSecurities held)
    {
        var companies = MergeCompanies(files);
        var debentureCodes = held.Debentures.Select(debenture => debenture.Code).ToHashSet(StringComparer.Ordinal);
        var declared = FindDeclaredCodes(files, held, companies, debentureCodes);
        var matched = MatchByTerms(files, held, companies, declared);
        return
        [
            .. declared.Select(pair => new Issuer(pair.Key, Describe(pair.Value), MatchSource.Declared)),
            .. matched.Select(pair => new Issuer(pair.Key, Describe(pair.Value), MatchSource.Matched)),
        ];

        Company Describe(Cnpj cnpj) => companies.GetValueOrDefault(cnpj) ?? new Company(cnpj, LegalName: null);
    }

    private static Dictionary<Cnpj, Company> MergeCompanies(IReadOnlyList<CompanyFile> files)
    {
        var companies = new Dictionary<Cnpj, Company>();
        foreach (var company in files.SelectMany(file => file.Companies))
        {
            companies[company.Cnpj] = companies.TryGetValue(company.Cnpj, out var older) ? older.Update(company) : company;
        }

        return companies;
    }

    private static Dictionary<string, Cnpj> FindDeclaredCodes(
        IReadOnlyList<CompanyFile> files, HeldSecurities held, Dictionary<Cnpj, Company> companies, HashSet<string> debentureCodes)
    {
        var declared = new Dictionary<string, Cnpj>(StringComparer.Ordinal);
        foreach (var (issuerCode, cnpj) in files.SelectMany(file => file.Codes))
        {
            declared[issuerCode] = cnpj;
        }

        // In a free text, only what is known to be the code of a debenture counts as one.
        foreach (var security in files.SelectMany(file => file.Securities))
        {
            foreach (var code in security.Codes.Where(debentureCodes.Contains))
            {
                declared[code[..IssuerCodeLength]] = security.Cnpj;
            }
        }

        // Some companies declare a wrong code. For them, what the funds write next to the share decides.
        foreach (var share in held.Shares.Where(share => companies.ContainsKey(share.IssuerCnpj)).OrderByDescending(share => share.FundCount))
        {
            declared.TryAdd(share.IssuerCode, share.IssuerCnpj);
        }

        return declared;
    }

    /// <summary>
    /// The only step that deduces. It demands the same issue date, maturity date and number of the issue, the four
    /// letters in the name of the company, a single candidate, and a company without another code.
    /// </summary>
    private static Dictionary<string, Cnpj> MatchByTerms(
        IReadOnlyList<CompanyFile> files, HeldSecurities held, Dictionary<Cnpj, Company> companies, Dictionary<string, Cnpj> declared)
    {
        var issuerCodes = held.Debentures.Select(debenture => debenture.Code[..IssuerCodeLength]).ToHashSet(StringComparer.Ordinal);
        var companiesWithCode = issuerCodes.Where(declared.ContainsKey).Select(code => declared[code]).ToHashSet();
        var companiesByTerms = files
            .SelectMany(file => file.Securities)
            .SelectMany(security => security.IssueDigits.Select(digit => (Terms: (security.IssueDate, security.MaturityDate, digit), security.Cnpj)))
            .Distinct()
            .ToLookup(item => item.Terms, item => item.Cnpj);

        var candidates =
            from debenture in held.Debentures
            let issuerCode = debenture.Code[..IssuerCodeLength]
            where !declared.ContainsKey(issuerCode)
                && debenture is { IssueDate: not null, MaturityDate: not null }
                && char.IsAsciiDigit(debenture.Code[^1])
            from cnpj in companiesByTerms[(debenture.IssueDate, debenture.MaturityDate, debenture.Code[^1] - '0')]
            where !companiesWithCode.Contains(cnpj) && IsAbbreviation(issuerCode, companies.GetValueOrDefault(cnpj)?.LegalName)
            group debenture by (IssuerCode: issuerCode, Cnpj: cnpj) into match
            select (match.Key.IssuerCode, match.Key.Cnpj, Count: match.Count());

        // One company for each code, and then one code for each company. A tie means that nobody knows.
        return candidates
            .GroupBy(candidate => candidate.IssuerCode, StringComparer.Ordinal)
            .Select(SingleBest)
            .OfType<(string IssuerCode, Cnpj Cnpj, int Count)>()
            .GroupBy(candidate => candidate.Cnpj)
            .Select(SingleBest)
            .OfType<(string IssuerCode, Cnpj Cnpj, int Count)>()
            .ToDictionary(match => match.IssuerCode, match => match.Cnpj, StringComparer.Ordinal);
    }

    private static (string IssuerCode, Cnpj Cnpj, int Count)? SingleBest(IEnumerable<(string IssuerCode, Cnpj Cnpj, int Count)> candidates)
    {
        var best = candidates.OrderByDescending(candidate => candidate.Count).Take(2).ToList();
        return best.Count == 1 || best[0].Count > best[1].Count ? best[0] : null;
    }

    /// <summary>
    /// Whether the letters of the code appear in the name of the company, in order and from the first one: PFOR is
    /// Prio Forte. An A at the end may stand for "S.A.", as in TSSA.
    /// </summary>
    private static bool IsAbbreviation(string issuerCode, string? companyName)
    {
        var words = Words(companyName ?? string.Empty);
        return Matches(words) || Matches([.. words.Where(word => !GenericWords.Contains(word))]);

        bool Matches(List<string> name)
        {
            if (name.Count == 0 || name[0][0] != issuerCode[0])
            {
                return false;
            }

            var found = 0;
            foreach (var letter in name.SelectMany(word => word))
            {
                if (found < IssuerCodeLength && letter == issuerCode[found])
                {
                    found++;
                }
            }

            return found == IssuerCodeLength || (found == IssuerCodeLength - 1 && issuerCode[^1] == 'A');
        }
    }

    /// <summary>The words in capital letters, without accents and without "S.A.".</summary>
    private static List<string> Words(string name)
    {
        var letters = name.ToUpperInvariant().Normalize(NormalizationForm.FormD)
            .Where(letter => CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark)
            .Select(letter => char.IsAsciiLetterOrDigit(letter) ? letter : ' ');
        return [.. $" {string.Concat(letters)} "
            .Replace(" S A ", " ", StringComparison.Ordinal)
            .Replace(" SA ", " ", StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }
}
