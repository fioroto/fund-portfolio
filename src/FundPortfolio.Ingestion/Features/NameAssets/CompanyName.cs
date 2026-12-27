using System.Text.RegularExpressions;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Chooses how the screen calls a company.</summary>
internal static partial class CompanyName
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase;
    private const int TimeoutInMilliseconds = 1000;
    private const int ShortestCutName = 5;
    private const int ShortestAbbreviatedWord = 3;

    /// <summary>With fewer letters than this, any word seems to contain the abbreviation.</summary>
    private const int ShortestAbbreviation = 4;

    /// <param name="tradeName">What the company calls itself at CVM. May be years old.</param>
    /// <param name="legalName">Its registered name. Up to date, and often long.</param>
    /// <param name="shortNames">What the exchange calls it, the most common first. Up to date, but abbreviated: "SID NACIONAL".</param>
    /// <returns>The name that agrees with the exchange, without what comes after the short name.</returns>
    public static string? Choose(string? tradeName, string? legalName, params IReadOnlyList<string> shortNames)
    {
        if (shortNames.Count == 0)
        {
            return ChooseWithoutExchange(tradeName, legalName) is { } name ? TitleCase.Apply(name) : null;
        }

        string[] names = [.. new[] { tradeName, legalName }.OfType<string>()];
        foreach (var shortName in shortNames)
        {
            var match = names.FirstOrDefault(name => Join(name) == Join(shortName)) ?? names.FirstOrDefault(name => Agrees(shortName, name, names));
            if (match is not null)
            {
                return TitleCase.Apply(CutAfter(shortName, WithoutLegalForm(match)));
            }
        }

        return TitleCase.Apply(WithoutLegalForm(shortNames[0]));
    }

    /// <summary>"BCO DAYCOVAL S/A" is "BANCO DAYCOVAL".</summary>
    public static string WithoutLegalForm(string name) =>
        LegalForm().Replace(AbbreviatedBank().Replace(CourtProtection().Replace(name, string.Empty), "BANCO").Trim(), string.Empty).Trim(' ', '-', ',', '.');

    /// <summary>What two spellings of the same name have in common.</summary>
    public static string ToKey(string name) =>
        string.Concat(Words(WithoutLegalForm(name)).Select(word => word == "COMPANHIA" ? "CIA" : word));

    /// <summary>
    /// "PETROBRAS PN EDJ N2" is the short name of the company, the class of the share and the tier of the market.
    /// "ALLDON" is only the code of the company and the class.
    /// </summary>
    public static string? FromShareName(string shareName)
    {
        if (CodeAndClass().IsMatch(shareName))
        {
            return null;
        }

        var match = ShareClass().Match(shareName);
        var name = (match.Success ? match.Groups["name"].Value : shareName).Trim();
        return name.Length > 0 ? name : null;
    }

    /// <summary>Without the exchange, the trade name is only good when it shortens the legal one.</summary>
    private static string? ChooseWithoutExchange(string? tradeName, string? legalName)
    {
        var trade = tradeName is null ? null : WithoutLegalForm(tradeName);
        var legal = legalName is null ? null : WithoutLegalForm(legalName);
        if (legal is null || trade is null)
        {
            return legal ?? trade;
        }

        var tradeWords = Words(trade);
        var legalWords = Words(legal);
        var shortens = trade.Length < legal.Length && tradeWords.Length > 0
            && (string.Concat(legalWords).Contains(string.Concat(tradeWords), StringComparison.Ordinal)
                || tradeWords.All(word => legalWords.Any(other => other.StartsWith(word, StringComparison.Ordinal))));
        return shortens ? trade : legal;
    }

    /// <summary>
    /// Whether each word of the short name shortens a word of the full name, or is made of the initials of one of the
    /// names: "P.ACUCAR-CBD" agrees with "PÃO DE AÇÚCAR", whose legal name is "CIA BRASILEIRA DE DISTRIBUIÇÃO". When the
    /// exchange is the one that says more ("INDS ROMI"), the full name has to be inside the short one.
    /// </summary>
    private static bool Agrees(string shortName, string name, string[] names)
    {
        var words = Words(WithoutLegalForm(name));
        var shortWords = WithoutTrailingSA(Words(shortName));
        return shortWords.Length > 0 && words.Length > 0
            && (string.Concat(words).Contains(string.Concat(shortWords), StringComparison.Ordinal)
                || shortWords.All(shortWord => words.Any(word => Shortens(shortWord, word)) || names.Any(other => Initials(other) == shortWord))
                || words.All(word => shortWords.Contains(word, StringComparer.Ordinal)));
    }

    /// <summary>"SID" shortens "SIDERURGICA", "EQTL" shortens "EQUATORIAL" and "PETRORECSA" shortens "PETRORECONCAVO".</summary>
    private static bool Shortens(string shortWord, string word)
    {
        const string GluedLegalForm = "SA";
        return word.StartsWith(shortWord, StringComparison.Ordinal)
            || (word.Length >= ShortestAbbreviatedWord && shortWord.StartsWith(word, StringComparison.Ordinal))
            || (shortWord.Length >= ShortestCutName + GluedLegalForm.Length
                && shortWord.EndsWith(GluedLegalForm, StringComparison.Ordinal)
                && word.StartsWith(shortWord[..^GluedLegalForm.Length], StringComparison.Ordinal))
            || (shortWord.Length >= ShortestAbbreviation && shortWord[0] == word[0] && HasInOrder(word, shortWord));
    }

    private static bool HasInOrder(string word, string letters)
    {
        var found = 0;
        foreach (var letter in word)
        {
            if (found < letters.Length && letter == letters[found])
            {
                found++;
            }
        }

        return found == letters.Length;
    }

    /// <summary>"CIA BRASILEIRA DE DISTRIBUIÇÃO" is "CBD".</summary>
    private static string Initials(string name) =>
        string.Concat(Words(WithoutLegalForm(name)).Where(word => word.Length >= ShortestAbbreviatedWord).Select(word => word[0]));

    /// <summary>"VAMOS LOCAÇÃO DE CAMINHÕES, MÁQUINAS E EQUIPAMENTOS" becomes "VAMOS", since the exchange stops there.</summary>
    private static string CutAfter(string shortName, string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var words = parts.Select(part => string.Concat(Words(part))).ToArray();
        var ends = WithoutTrailingSA(Words(shortName)).Select(shortWord => FindEnd(shortWord, words)).ToArray();
        if (ends.Length == 0 || ends.Contains(-1))
        {
            return name;
        }

        var cut = string.Join(' ', parts.Take(ends.Max() + 1)).Trim(' ', '-', ',', '.');
        return cut.Count(char.IsLetterOrDigit) >= ShortestCutName ? cut : name;
    }

    /// <summary>The word in which a short word ends. "BBSEGURIDADE" starts in "BB" and ends in "SEGURIDADE".</summary>
    private static int FindEnd(string shortWord, string[] words)
    {
        for (var start = 0; start < words.Length; start++)
        {
            var rest = shortWord;
            for (var index = start; index < words.Length; index++)
            {
                if (words[index].Length == 0)
                {
                    continue;
                }

                if (words[index].StartsWith(rest, StringComparison.Ordinal))
                {
                    return index;
                }

                if (!rest.StartsWith(words[index], StringComparison.Ordinal))
                {
                    break;
                }

                rest = rest[words[index].Length..];
            }
        }

        return -1;
    }

    private static string Join(string name)
    {
        var joined = string.Concat(Words(name));
        return joined.EndsWith("SA", StringComparison.Ordinal) ? joined[..^2] : joined;
    }

    private static string[] WithoutTrailingSA(string[] words) => words is [.. var others, "SA"] ? others : words;

    /// <summary>The words in capital letters, without accents and punctuation: "S.A." and "S/A" become "SA", and "C&amp;A" becomes "CEA".</summary>
    private static string[] Words(string name)
    {
        var separated = DotBeforeWord().Replace(name.ToUpperInvariant().WithoutAccents(), ". ").Replace('-', ' ').Replace('&', 'E');
        var letters = separated.Where(letter => char.IsAsciiLetterOrDigit(letter) || letter == ' ');
        return [.. string.Concat(letters).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => word == "BCO" ? "BANCO" : word)];
    }

    [GeneratedRegex(@"\s*[-–]?\s*\(?\s*EM RECUPERA[CÇ][AÃ]O JUDICIAL\)?", Options, TimeoutInMilliseconds)]
    private static partial Regex CourtProtection();

    [GeneratedRegex(@"\bBCO\b", Options, TimeoutInMilliseconds)]
    private static partial Regex AbbreviatedBank();

    /// <summary>
    /// "S.A." or "LTDA" at the end, even when the text stops in the middle of it ("BANCO INBURSA S") or a manager adds
    /// a number to it ("COSAN S.A.1"); "S.A." and whatever comes after it; and "S.A." at the start.
    /// </summary>
    [GeneratedRegex(@"[\s,\-]*\b(S\s*[./]?\s*A\b\.?|S[./]?|S[./]A\.?\d|LTDA\.?(\s*-?\s*(ME|EPP))?)\s*$|\s+S\s*[./]?\s*A\b\.?\s.*$|^S\s*[./]?\s*A\b\.?\s+", Options, TimeoutInMilliseconds)]
    private static partial Regex LegalForm();

    [GeneratedRegex(@"\.(?=\w{3})", Options, TimeoutInMilliseconds)]
    private static partial Regex DotBeforeWord();

    [GeneratedRegex("^[A-Z0-9]{4}(ON|PN[A-H]?|UNT?)$", Options, TimeoutInMilliseconds)]
    private static partial Regex CodeAndClass();

    [GeneratedRegex(@"^(?<name>.*?)(^|\s+)(ON|PN[A-H]?|UNT|DR[NE1-3]|BDR ETF)\b", Options, TimeoutInMilliseconds)]
    private static partial Regex ShareClass();
}
