/// <summary>
/// Reads the year that a sentence names, as figures ("1952") or as an English speaker says it ("nineteen fifty two").
/// A number that counts something ("2000 pounds", "two thousand people") is no year, and neither is a decade ("1950-luvulla", "1950-talet", "los años 1950").
/// </summary>
public static class Years
{
    public const int Earliest = 1850;

    private static readonly Dictionary<string, int> Units = new(StringComparer.Ordinal)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9,
    };

    private static readonly Dictionary<string, int> Teens = new(StringComparer.Ordinal)
    {
        ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19,
    };

    private static readonly Dictionary<string, int> Tens = new(StringComparer.Ordinal)
    {
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };

    private static readonly HashSet<string> Leads = new(StringComparer.Ordinal) { "in", "of", "since", "until", "till", "by", "from", "to", "around", "about", "during", "summer", "winter", "spring", "autumn", "year" };

    // What a number counts, by language: money and the things people most often give a number of. A number followed by one of these is an amount
    private static readonly IReadOnlySet<string>[] Counted =
    [
        new HashSet<string>(StringComparer.Ordinal)
        {
            "pounds", "pound", "dollars", "dollar", "euros", "euro", "shillings", "guineas", "pence", "francs", "marks", "quid", "bucks", "people", "men", "women", "children", "soldiers", "workers",
            "miles", "kilometres", "kilometers", "feet", "metres", "meters", "yards", "acres", "hectares", "tons", "tonnes", "kilos", "times", "sheep", "cows", "cattle", "head", "books", "houses",
        },
        new HashSet<string>(StringComparer.Ordinal)
        {
            "markkaa", "euroa", "kruunua", "dollaria", "puntaa", "ruplaa", "penniä", "ihmistä", "henkeä", "miestä", "naista", "lasta", "sotilasta", "kilometriä", "metriä", "hehtaaria", "kiloa", "tonnia",
            "kertaa", "kappaletta", "asukasta", "lehmää", "kirjaa",
        },
        new HashSet<string>(StringComparer.Ordinal)
        {
            "kronor", "kr", "euro", "dollar", "pund", "mark", "öre", "personer", "människor", "män", "kvinnor", "barn", "soldater", "kilometer", "meter", "mil", "hektar", "kilo", "ton", "gånger", "stycken",
            "invånare", "kor", "böcker",
        },
        new HashSet<string>(StringComparer.Ordinal)
        {
            "mark", "reichsmark", "euro", "dollar", "pfund", "pfennig", "franken", "schilling", "menschen", "leute", "mann", "männer", "frauen", "kinder", "soldaten", "kilometer", "meter", "hektar", "kilo",
            "tonnen", "mal", "stück", "einwohner", "kühe", "bücher",
        },
        new HashSet<string>(StringComparer.Ordinal)
        {
            "pesetas", "euros", "pesos", "dólares", "libras", "duros", "reales", "personas", "hombres", "mujeres", "niños", "soldados", "kilómetros", "metros", "hectáreas", "kilos", "toneladas", "veces",
            "habitantes", "vacas", "libros",
        },
    ];

    // The word for a decade that Finnish and Swedish join to the number with a hyphen: "1950-luvulla", "1950-talet"
    private static readonly string[] Decades = ["luku", "luvu", "tal"];

    /// <param name="sentence">One sentence.</param>
    /// <param name="latest">No later year counts.</param>
    /// <returns>The first year the sentence names, or null.</returns>
    /// <param name="tongue">A year said in words is only read in English. In every other language only a year written in figures counts.</param>
    public static int? In(string sentence, int latest, Tongue tongue = Tongue.English)
    {
        var tokens = Words.Tokens(sentence);
        var words = tokens.Select(t => t.Word).ToList();

        for (var i = 0; i < words.Count; i++)
        {
            var length = 1;
            // A year in words counts at the start of a sentence or after a word that leads to a date: "I was nineteen, twenty maybe" names no year
            var year = Figures(words[i]) ?? (tongue == Tongue.English && (i == 0 || Leads.Contains(words[i - 1])) ? Spoken(words, i, out length) : null);

            if (year is >= Earliest && year <= latest && !IsAmount(sentence, tokens, i, i + length - 1, tongue) && !IsDecade(sentence, tokens, i, tongue))
            {
                return year;
            }
        }

        return null;
    }

    private static int? Figures(string word) => word.Length == 4 && word.All(char.IsAsciiDigit) ? int.Parse(word, CultureInfo.InvariantCulture) : null;

    /// <summary>Whether the number from one word to another counts money or things: the next word says what, or a sign of money stands beside it.</summary>
    private static bool IsAmount(string sentence, List<Token> tokens, int first, int last, Tongue tongue)
    {
        static bool IsMoney(char c) => c is '£' or '$' or '€' or '¥';

        if (tokens[first].Start > 0 && IsMoney(sentence[tokens[first].Start - 1]))
        {
            return true;
        }

        var after = sentence[tokens[last].End..].TrimStart();
        return after.Length > 0 && IsMoney(after[0]) || last + 1 < tokens.Count && Counted[(int)tongue].Contains(tokens[last + 1].Word);
    }

    /// <summary>Whether the figures name ten years and not one: "1950-luvulla", "1950-talet", "los años 1950".</summary>
    private static bool IsDecade(string sentence, List<Token> tokens, int at, Tongue tongue)
    {
        if (tongue == Tongue.Spanish)
        {
            return at >= 1 && tokens[at - 1].Word == "años";
        }

        if (tongue is not (Tongue.Finnish or Tongue.Swedish) || at + 1 >= tokens.Count)
        {
            return false;
        }

        var between = sentence[tokens[at].End..tokens[at + 1].Start];
        return between is "-" or "‐" or "–" && Decades.Any(d => tokens[at + 1].Word.StartsWith(d, StringComparison.Ordinal));
    }

    /// <summary>"eighteen ninety", "nineteen oh five", "nineteen fifty two", "nineteen hundred", "two thousand", "two thousand and three", "twenty ten", "twenty twenty one".</summary>
    /// <param name="length">How many words the year takes.</param>
    private static int? Spoken(IReadOnlyList<string> words, int at, out int length)
    {
        string? Word(int offset) => at + offset < words.Count ? words[at + offset] : null;
        length = 2;

        if (Word(0) == "two" && Word(1) == "thousand")
        {
            var next = Word(2) == "and" ? 3 : 2;

            if (Below100(Word(next), Word(next + 1), out var taken) is not { } more)
            {
                return 2000;
            }

            length = next + taken;
            return 2000 + more;
        }

        var century = Word(0) switch { "eighteen" => 1800, "nineteen" => 1900, "twenty" => 2000, _ => 0 };

        if (century == 0)
        {
            return null;
        }

        if (Word(1) == "hundred" && century < 2000)
        {
            return century;
        }

        if (Word(1) is "oh" or "o" && Word(2) is { } unit && Units.TryGetValue(unit, out var small))
        {
            length = 3;
            return century + small;
        }

        // "twenty one" alone is a number and no year: after "twenty" only ten and above make a year
        if (Below100(Word(1), Word(2), out var after) is { } rest && rest >= 10)
        {
            length = 1 + after;
            return century + rest;
        }

        return null;
    }

    /// <param name="length">How many words the number takes.</param>
    private static int? Below100(string? first, string? second, out int length)
    {
        length = 1;

        if (first == null)
        {
            return null;
        }

        if (Teens.TryGetValue(first, out var teen))
        {
            return teen;
        }

        if (Tens.TryGetValue(first, out var ten))
        {
            var hasUnit = second != null && Units.ContainsKey(second);
            length = hasUnit ? 2 : 1;
            return ten + (hasUnit ? Units[second!] : 0);
        }

        return Units.TryGetValue(first, out var one) ? one : null;
    }
}
