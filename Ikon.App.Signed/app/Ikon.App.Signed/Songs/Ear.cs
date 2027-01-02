/// <summary>Counts syllables and hears rhymes. English words are looked up, because English is not spelled as it sounds.</summary>
public sealed class Ear
{
    private const string VowelLetters = "aeiouyаеёиоуыэюяіїєαεηιουω";
    private const string FinnishPairs = "aa ee ii oo uu yy ää öö ai ei oi ui yi äi öi au eu iu ou ey iy äy öy ie uo yö";

    private readonly bool _isEnglish;
    private readonly bool _isFinnish;
    private readonly IReadOnlyDictionary<string, (int Syllables, string[] Endings)> _words;

    private Ear(string language, IReadOnlyDictionary<string, (int, string[])> words)
    {
        _isEnglish = IsEnglish(language);
        _isFinnish = language.StartsWith("fi", StringComparison.OrdinalIgnoreCase);
        _words = words;
    }

    /// <summary>How many syllables two lines that belong together may differ. The count is less certain where it is made from letters.</summary>
    public int Slack => _isEnglish ? 2 : 3;

    /// <param name="lines">Everything that will be asked about. Only these words are looked up.</param>
    public static Ear For(string language, IEnumerable<string> lines) => new(language, IsEnglish(language) ? Look([.. lines.SelectMany(Words)]) : new Dictionary<string, (int, string[])>());

    private static bool IsEnglish(string language) => language.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the list of words from beginning to end, and keeps only what is asked for: all of it would fill the memory.</summary>
    private static Dictionary<string, (int, string[])> Look(HashSet<string> wanted)
    {
        var found = new Dictionary<string, (int, string[])>();
        using var stream = typeof(Ear).Assembly.GetManifestResourceStream("english.txt.gz") ?? throw new InvalidOperationException("english.txt.gz is not in the app");
        using var reader = new StreamReader(new GZipStream(stream, CompressionMode.Decompress));

        while (reader.ReadLine() is { } row)
        {
            var end = row.IndexOf(' ');

            if (wanted.Contains(row[..end]))
            {
                var parts = row.Split(' ');
                found[parts[0]] = (int.Parse(parts[1], CultureInfo.InvariantCulture), parts[2..]);
            }
        }

        return found;
    }

    public static IReadOnlyList<string> Words(string line) => [.. LyricRules.Plain(line).Split(' ', StringSplitOptions.RemoveEmptyEntries)];

    public static string LastWord(string line) => Words(line) is { Count: > 0 } words ? words[^1] : "";

    /// <returns>Null for writing that doesn't show its syllables.</returns>
    public int? Syllables(string line)
    {
        var total = 0;

        foreach (var word in Words(line))
        {
            if (_words.TryGetValue(word, out var known))
            {
                total += known.Syllables;
                continue;
            }

            if (Count(word) is not { } count)
            {
                return null;
            }

            total += count;
        }

        return total;
    }

    private int? Count(string word)
    {
        // Chinese, Japanese and Korean: nearly every sign is a syllable
        if (word.Any(c => c is >= '\u3040' and <= '\u30ff' or >= '\u4e00' and <= '\u9fff' or >= '\uac00' and <= '\ud7a3'))
        {
            return word.Length;
        }

        if (word.All(char.IsDigit))
        {
            return word.Length;
        }

        var letters = _isFinnish ? word : Bare(word);
        var groups = Regex.Matches(letters, $"[{VowelLetters}äöå]+");

        if (groups.Count == 0)
        {
            return word.Any(c => c is > '\u0590' and < '\u1000') ? null : 1;
        }

        if (_isFinnish)
        {
            return groups.Sum(g => FinnishSyllables(g.Value));
        }

        return _isEnglish && groups.Count > 1 && Regex.IsMatch(letters, "[^aeiouyl]e$") ? groups.Count - 1 : groups.Count;
    }

    private static int FinnishSyllables(string vowels)
    {
        var count = 0;

        for (var i = 0; i < vowels.Length; i++, count++)
        {
            if (i + 1 < vowels.Length && FinnishPairs.Contains(vowels.Substring(i, 2), StringComparison.Ordinal))
            {
                i++;
            }
        }

        return count;
    }

    /// <returns>Null when the letters don't tell. The judge model then decides whether the lines rhyme.</returns>
    public bool? Rhymes(string first, string second)
    {
        var (a, b) = (LastWord(first), LastWord(second));

        if (a.Length == 0 || b.Length == 0)
        {
            return false;
        }

        if (_words.TryGetValue(a, out var one) && _words.TryGetValue(b, out var two))
        {
            return one.Endings.Any(x => two.Endings.Any(y => Alike(x) == Alike(y)));
        }

        return EndAlike(a, b) ? true : _isEnglish && _words.Count > 0 && (_words.ContainsKey(a) || _words.ContainsKey(b)) ? false : null;
    }

    /// <summary>Sounds that singers rhyme with each other: time and fine, his and miss.</summary>
    private static string Alike(string ending) => Regex.Replace(ending, @"\b(M|NG)$", "N").Replace("Z", "S", StringComparison.Ordinal);

    private static bool EndAlike(string a, string b)
    {
        var (x, y) = (Ending(Bare(a)), Ending(Bare(b)));
        return x.Length >= 2 && x == y;
    }

    /// <summary>From the last vowels on. A vowel alone is too little, so it takes the sound before it along.</summary>
    private static string Ending(string word)
    {
        var match = Regex.Match(word, $"[{VowelLetters}]+[^{VowelLetters}]*$");
        return !match.Success ? "" : match.Length >= 2 ? match.Value : word[Math.Max(0, match.Index - 1)..];
    }

    /// <summary>Letters without their marks.</summary>
    private static string Bare(string word) => new([.. word.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);
}
