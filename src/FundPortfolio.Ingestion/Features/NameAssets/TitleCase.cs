using System.Text.RegularExpressions;
using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>CVM writes most names in capital letters, and many without accents. The screen shows them the way people write them.</summary>
internal static partial class TitleCase
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture;
    private const int TimeoutInMilliseconds = 1000;
    private const int LongestAcronym = 3;

    /// <summary>In lower case, unless they come first or last.</summary>
    private static readonly HashSet<string> Particles = new(StringComparer.Ordinal)
    {
        "DE", "DO", "DA", "DOS", "DAS", "E", "EM", "NO", "NA", "NOS", "NAS", "POR", "COM", "PARA", "OF", "AND", "THE", "FOR", "IN", "TO", "EX",
    };

    /// <summary>"RENT A CAR" has a particle, and "CLASS A" has a letter that tells one class from another.</summary>
    private static readonly HashSet<string> WordsBeforeLetter = new(StringComparer.Ordinal)
    {
        "CLASS", "CLASSE", "CL", "CLS", "SUBCLASSE", "SERIE", "SERIES", "SHARE", "SHARES", "FUND", "FUNDO", "SP", "SEG", "PORT", "FEEDER",
    };

    /// <summary>Words of up to three letters that are not acronyms.</summary>
    private static readonly HashSet<string> ShortWords = new(StringComparer.Ordinal)
    {
        // Portuguese
        "ACO", "BOA", "BOM", "CIA", "COM", "DEB", "EST", "FIN", "GAS", "IND", "INV", "LAR", "LIM", "LOG", "LUZ", "MAR", "MEL", "MEZ", "NAO", "OI", "PAN",
        "PAR", "PRE", "REC", "RIO", "SAO", "SEN", "SER", "SID", "SOL", "SUB", "SUL", "TEC", "UM", "VIA",
        // English
        "ACC", "AIR", "ALL", "ALT", "AS", "AT", "BAY", "BIG", "BIO", "BOX", "BY", "CAP", "CAR", "CO", "COS", "DAY", "ECO", "ELI", "EQ", "EXT", "FED",
        "FUN", "INC", "INT", "IT", "KEY", "LTD", "MAX", "NEO", "NEW", "NOW", "NU", "OFF", "OIL", "ON", "ONE", "OPT", "OUT", "OWN", "PRO", "RED", "SEA", "SEG",
        "SKY", "SUN", "TOP", "TWO", "UP", "VAN", "VOL", "WE", "YUM",
    };

    /// <summary>Acronyms and brands that the general rule gets wrong.</summary>
    private static readonly Dictionary<string, string> Brands = new(
        [
            .. from word in new[]
               {
                   "ABRDN", "ACWI", "ARX", "BNDES", "CEEE", "EAFE", "FIDC", "FTSE", "IABR", "IBRX", "IDIV", "IFIX", "IFNC", "IMAT", "IPCA", "ITBR", "LBMA",
                   "MSCI", "MVIS", "NEOS", "NYSE", "PIBB", "PIMCO", "REIT", "UCITS",
               }
               select KeyValuePair.Create(word, word),
            new("ISHARES", "iShares"),
            new("VANECK", "VanEck"),
            new("KRANESHARES", "KraneShares"),
            new("PROSHARES", "ProShares"),
            new("WISDOMTREE", "WisdomTree"),
            new("REITS", "REITs"),
            new("ETFS", "ETFs"),
            new("ADRS", "ADRs"),
            new("SPA", "SpA"),
        ],
        StringComparer.Ordinal);

    /// <summary>
    /// Words that lose the accent in many names, by the word without it. Only those that no other language writes
    /// without the accent: "America" and "Junior" stay out, because of "Bank of America".
    /// </summary>
    private static readonly Dictionary<string, string> AccentedWords = new[]
    {
        "Açúcar", "Agrícola", "Agronegócio", "Água", "Águas", "Amazônia", "Ceará", "Comércio", "Concessionária", "Crédito", "Créditos", "Debênture",
        "Debêntures", "Econômica", "Elétrica", "Energética", "Ginástica", "Goiás", "Imobiliária", "Imobiliário", "Imobiliários", "Índice", "Indústria",
        "Itaú", "Itaúsa", "Logística", "Multiestratégia", "Não", "Paraná", "Petróleo", "Previdência", "Público", "Públicos", "Química", "Recebíveis", "São",
        "Saúde", "Série", "Serviços", "Siderúrgica", "Título", "Títulos", "União", "Veículos",
    }.ToDictionary(word => word.ToUpperInvariant().WithoutAccents(), StringComparer.Ordinal);

    public static string Apply(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Select((word, index) => IsParticle(words, index)
            ? word.ToLowerInvariant()
            : Token().Replace(word, match => Spell(match, word))));
    }

    private static bool IsParticle(string[] words, int index)
    {
        if (index == 0 || index == words.Length - 1)
        {
            return false;
        }

        var word = words[index].ToUpperInvariant();
        return Particles.Contains(word)
            || (word == "A" && !WordsBeforeLetter.Contains(words[index - 1].ToUpperInvariant().WithoutAccents()));
    }

    private static string Spell(Match token, string word)
    {
        var text = token.Value.ToUpperInvariant();
        var plain = text.WithoutAccents();
        var before = token.Index > 0 ? word[token.Index - 1] : ' ';
        if (before is '\'' or '’')
        {
            return Capitalize(text);
        }

        // "AMAZON.COM"
        if (before == '.' && text.Length > 1 && token.Index > 1)
        {
            return text.ToLowerInvariant();
        }

        if (Brands.TryGetValue(plain, out var brand))
        {
            return brand;
        }

        if (text == plain && AccentedWords.TryGetValue(plain, out var accented))
        {
            return accented;
        }

        var hasVowel = plain.Any(letter => "AEIOU".Contains(letter, StringComparison.Ordinal));
        var isAcronym = text.Any(char.IsDigit)
            || RomanNumeral().IsMatch(text)
            || (!ShortWords.Contains(plain) && (!hasVowel || (text.Length <= LongestAcronym && text == plain)));
        return isAcronym ? text : Capitalize(LostTilde().Replace(text, match => match.Value switch
        {
            "CAO" => "ÇÃO",
            "COES" => "ÇÕES",
            "SAO" => "SÃO",
            _ => "SÕES",
        }));
    }

    private static string Capitalize(string text) => text[..1] + text[1..].ToLowerInvariant();

    [GeneratedRegex(@"[\p{L}\p{N}]+", Options, TimeoutInMilliseconds)]
    private static partial Regex Token();

    [GeneratedRegex("^X{0,3}(IX|IV|V?I{0,3})$", Options, TimeoutInMilliseconds)]
    private static partial Regex RomanNumeral();

    /// <summary>"GERACAO" is "GERAÇÃO": Portuguese has no other word with these endings.</summary>
    [GeneratedRegex("(CAO|COES|SAO|SOES)$", Options, TimeoutInMilliseconds)]
    private static partial Regex LostTilde();
}
