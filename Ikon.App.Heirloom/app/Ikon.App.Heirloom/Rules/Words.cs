/// <summary>One word of something said or written, and where it is in the text.</summary>
/// <param name="Word">The word in lower case, with a straight apostrophe.</param>
public readonly record struct Token(string Word, int Start, int End);

/// <summary>How text is read as words. Two texts have the same words when their tokens are equal, whatever their capitals and punctuation.</summary>
public static partial class Words
{
    private static readonly IReadOnlySet<string>[] Sounds =
    [
        new HashSet<string>(StringComparer.Ordinal) { "um", "uh", "er", "erm", "uhm", "umm", "hmm", "mm", "mhm", "ah", "eh" },
        new HashSet<string>(StringComparer.Ordinal) { "öö", "ööh", "hmm", "mm", "mhm" },
        new HashSet<string>(StringComparer.Ordinal) { "öh", "eh", "hm", "hmm", "mm", "mhm" },
        new HashSet<string>(StringComparer.Ordinal) { "äh", "ähm", "hm", "hmm", "mm", "mhm" },
        new HashSet<string>(StringComparer.Ordinal) { "eh", "em", "hmm", "mm", "mhm" },
    ];

    /// <summary>
    /// Sounds a speaker of a language makes while thinking. They are no part of the story, so leaving them out loses nothing.
    /// Each language has its own, because a sound of one is a word of another: "um" and "er" are words in German.
    /// </summary>
    public static IReadOnlySet<string> Fillers(Tongue tongue = Tongue.English) => Sounds[(int)tongue];

    private static readonly IReadOnlySet<string>[] Nots =
    [
        new HashSet<string>(StringComparer.Ordinal) { "not", "no", "never", "nor", "neither", "none", "nobody", "nothing", "nowhere", "cannot" },
        new HashSet<string>(StringComparer.Ordinal)
        {
            "en", "et", "ei", "emme", "ette", "eivät", "älä", "älkää", "enkä", "etkä", "eikä", "emmekä", "ettekä", "eivätkä", "etten", "ettet", "ettei", "ettemme", "ettette", "etteivät",
            "ellen", "ellet", "ellei", "ellemme", "ellette", "elleivät", "jotten", "jottet", "jottei", "miksei",
        },
        new HashSet<string>(StringComparer.Ordinal) { "inte", "ej", "icke", "aldrig", "ingen", "inget", "inga", "ingenting", "ingenstans", "varken", "nej" },
        new HashSet<string>(StringComparer.Ordinal) { "nicht", "kein", "keine", "keinen", "keinem", "keiner", "keines", "nie", "niemals", "nichts", "niemand", "niemanden", "niemandem", "nirgends", "nirgendwo", "weder", "nein" },
        new HashSet<string>(StringComparer.Ordinal) { "no", "nunca", "jamás", "ni", "nadie", "nada", "ningún", "ninguno", "ninguna", "ningunos", "ningunas", "tampoco" },
    ];

    /// <summary>
    /// Whether a word turns what is said into its opposite: "not", "never", "no", and in English any word that ends in "n't".
    /// Finnish inflects its "not" (en, et, ei, emme, ette, eivät) and joins it to other words (ettei, eikä), so each language has its own list.
    /// </summary>
    public static bool IsNot(string word, Tongue tongue = Tongue.English) => Nots[(int)tongue].Contains(word) || tongue == Tongue.English && word.EndsWith("n't", StringComparison.Ordinal);

    /// <summary>
    /// The words of a stretch that say "not", in order. One that is said twice in a row, with nothing but a sound of thinking between, counts once:
    /// a speaker who starts again says it twice and means it once.
    /// </summary>
    public static List<string> NotsIn(IReadOnlyList<string> words, int first, int last, Tongue tongue)
    {
        var found = new List<string>();
        string? before = null;

        for (var i = first; i <= last; i++)
        {
            if (Fillers(tongue).Contains(words[i]))
            {
                continue;
            }

            if (IsNot(words[i], tongue) && words[i] != before)
            {
                found.Add(words[i]);
            }

            before = words[i];
        }

        return found;
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’][\p{L}]+)*", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    public static List<Token> Tokens(string text)
    {
        var tokens = new List<Token>();

        foreach (Match match in Word().Matches(text))
        {
            tokens.Add(new Token(match.Value.Replace('’', '\'').ToLowerInvariant(), match.Index, match.Index + match.Length));
        }

        return tokens;
    }

    public static List<string> Of(string text) => [.. Tokens(text).Select(t => t.Word)];

    public static int Count(string text) => Word().Count(text);

    /// <summary>What a person typed or said, as it may be given to a model between quotation marks: without those marks, and without line breaks.</summary>
    public static string Quoted(string text) => Regex.Replace(text.Replace("«", "").Replace("»", ""), @"\s+", " ").Trim();
}
