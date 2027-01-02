/// <summary>Where a sentence of the book lies among the words that were spoken: from the word numbered First to the word numbered Last, both counted from 0.</summary>
public readonly record struct Span(int First, int Last);

/// <summary>A sentence for the book, before it is known whether the teller said it.</summary>
/// <param name="Chapter">The key of a chapter, or anything else when the writer named none.</param>
/// <param name="Place">A place named in the sentence, or nothing.</param>
public sealed record Draft(string Text, string? Chapter = null, string? Place = null, bool IsQuote = false);

/// <summary>A sentence that the rules have passed, with the place of its words in what was spoken.</summary>
public sealed record Traced(string Text, Span Span, Chapter Chapter, int? Year, string? Place, bool IsQuote);

/// <summary>
/// The rule of the book: a sentence may only leave words out. Its words must all be among the spoken words, in the order they were spoken,
/// and each sentence must come after the one before it. Punctuation and capital letters are free.
/// A sentence may not leave out a "not", a "never" or a "no" that was said within its stretch or right beside it, because that would make it say the opposite.
/// </summary>
public static class Faithful
{
    /// <summary>A passage keeps at least this share of the words that were spoken, sounds of thinking aside. A tidying that drops more is not used.</summary>
    public const double LeastKept = 0.6;

    public const int MostSentences = 60;
    public const int LongestSentence = 80;

    /// <param name="from">The first spoken word that the sentence may use.</param>
    /// <returns>The shortest stretch that ends where the sentence's words are first complete, or null when the sentence has a word that was not spoken there.</returns>
    public static Span? Trace(IReadOnlyList<string> spoken, IReadOnlyList<string> sentence, int from)
    {
        if (sentence.Count == 0)
        {
            return null;
        }

        var at = from;

        foreach (var word in sentence)
        {
            while (at < spoken.Count && !string.Equals(spoken[at], word, StringComparison.Ordinal))
            {
                at++;
            }

            if (at >= spoken.Count)
            {
                return null;
            }

            at++;
        }

        var last = at - 1;
        var first = last;

        // Backwards from the end, so that the stretch does not start at an earlier, unrelated use of the first word
        for (var i = sentence.Count - 1; i >= 0; i--)
        {
            while (!string.Equals(spoken[first], sentence[i], StringComparison.Ordinal))
            {
                first--;
            }

            if (i > 0)
            {
                first--;
            }
        }

        return new Span(first, last);
    }

    /// <summary>Holds a tidied passage to the rule.</summary>
    /// <param name="about">The chapter of a sentence whose writer named none that exists.</param>
    /// <param name="thisYear">No later year counts as a year of the story.</param>
    /// <returns>The sentences with their places among the spoken words, or null when any sentence has a word that was not spoken, leaves out a "not" of its stretch, or too much was left out.</returns>
    public static IReadOnlyList<Traced>? Hold(string spoken, IReadOnlyList<Draft> drafts, Chapter about, int thisYear, Tongue tongue = Tongue.English)
    {
        var said = Words.Of(spoken);

        if (drafts.Count is 0 or > MostSentences)
        {
            return null;
        }

        var traced = new List<Traced>();
        var from = 0;
        var kept = 0;
        var hasQuote = false;

        foreach (var draft in drafts)
        {
            var text = Regex.Replace(draft.Text ?? "", @"\s+", " ").Trim();
            var words = Words.Of(text);

            if (words.Count > LongestSentence || Trace(said, words, from) is not { } span)
            {
                return null;
            }

            // "I did not love him" must not become "I did love him": every "not" of the stretch is still in the sentence
            if (!Words.NotsIn(said, span.First, span.Last, tongue).SequenceEqual(Words.NotsIn(words, 0, words.Count - 1, tongue), StringComparer.Ordinal))
            {
                return null;
            }

            // One sentence of a passage may stand alone on a page: the first that was chosen and is fit for it
            var isQuote = draft.IsQuote && !hasQuote && Quotes.MayStandAlone(text);
            hasQuote |= isQuote;
            traced.Add(new Traced(text, span, Chapters.Parse(draft.Chapter) ?? about, Years.In(text, thisYear, tongue), Places.Hold(draft.Place, text), isQuote));
            from = span.Last + 1;
            kept += words.Count(w => !Words.Fillers(tongue).Contains(w));
        }

        var told = said.Count(w => !Words.Fillers(tongue).Contains(w));
        return told == 0 || kept < told * LeastKept || LeavesOutNot(said, traced, tongue) ? null : traced;
    }

    /// <summary>
    /// Whether a "not" that no sentence kept stands right beside a sentence, sounds of thinking aside: "Never went we back" may not become "Went we back",
    /// and German and Swedish put it last ("Ich liebte ihn nicht"). A "not" among other words that were left out belongs to what was left out.
    /// </summary>
    private static bool LeavesOutNot(IReadOnlyList<string> said, IReadOnlyList<Traced> traced, Tongue tongue)
    {
        var isKept = new bool[said.Count];

        foreach (var sentence in traced)
        {
            for (var i = sentence.Span.First; i <= sentence.Span.Last; i++)
            {
                isKept[i] = true;
            }
        }

        int? Beside(int at, int step)
        {
            for (var i = at + step; i >= 0 && i < said.Count; i += step)
            {
                if (!Words.Fillers(tongue).Contains(said[i]))
                {
                    return i;
                }
            }

            return null;
        }

        for (var i = 0; i < said.Count; i++)
        {
            if (!isKept[i] && Words.IsNot(said[i], tongue) && (Beside(i, -1) is { } before && isKept[before] || Beside(i, 1) is { } after && isKept[after]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The app's own tidying, which needs no model: the words cut into sentences at each full stop, question mark and exclamation mark, or at the longest sentence,
    /// without the sounds of thinking. It adds no word, so it always keeps the rule. A full stop that belongs to a date ("3. Mai", "12. toukokuuta"),
    /// to a number or to a title ("Dr. Müller") ends no sentence.
    /// </summary>
    public static IReadOnlyList<Traced> Plainly(string spoken, Chapter about, int thisYear, Tongue tongue = Tongue.English)
    {
        var tokens = Words.Tokens(spoken);
        var traced = new List<Traced>();
        var start = 0;

        for (var i = 0; i < tokens.Count; i++)
        {
            var isLast = i == tokens.Count - 1;
            var gap = isLast ? "." : spoken[tokens[i].End..tokens[i + 1].Start];
            // A full stop inside a number, as in 3.5, ends nothing
            var isEnd = isLast || gap.IndexOfAny(['.', '?', '!']) >= 0 && gap.Any(char.IsWhiteSpace) && !IsInside(spoken, tokens, i, gap, tongue) || i - start + 1 >= LongestSentence;

            if (!isEnd)
            {
                continue;
            }

            var kept = Enumerable.Range(start, i - start + 1).Where(n => !Words.Fillers(tongue).Contains(tokens[n].Word)).ToList();

            if (kept.Count > 0)
            {
                var text = new StringBuilder();

                for (var k = 0; k < kept.Count; k++)
                {
                    var token = tokens[kept[k]];
                    var word = spoken[token.Start..token.End];
                    text.Append(k == 0 ? char.ToUpperInvariant(word[0]) + word[1..] : word);

                    if (k < kept.Count - 1)
                    {
                        // The comma or dash that followed the word is kept, and the full stop of a date or a title, unless the next word was left out
                        var between = kept[k + 1] == kept[k] + 1 ? spoken[token.End..tokens[kept[k + 1]].Start] : " ";
                        text.Append(between.Any(c => !char.IsWhiteSpace(c)) && between.All(c => c is ',' or ';' or ':' or '-' or '–' or '—' or '.' || char.IsWhiteSpace(c)) ? Regex.Replace(between, @"\s+", " ") : " ");
                    }
                }

                var mark = gap.FirstOrDefault(c => c is '.' or '?' or '!', '.');
                var sentence = text.Append(mark).ToString();
                traced.Add(new Traced(sentence, new Span(kept[0], kept[^1]), about, Years.In(sentence, thisYear, tongue), null, false));
            }

            start = i + 1;
        }

        return traced;
    }

    // Written with a full stop before a name
    private static readonly HashSet<string> Titles = new(StringComparer.Ordinal) { "mr", "mrs", "ms", "dr", "prof", "st", "hr", "fr", "sr", "sra", "srta", "dra" };

    // What a German ordinal is most often said of: "im 2. Weltkrieg", "in der 3. Klasse"
    private static readonly HashSet<string> Counted = new(StringComparer.Ordinal)
    {
        "weltkrieg", "klasse", "stock", "mal", "tag", "jahr", "lebensjahr", "schuljahr", "lehrjahr", "semester", "kind", "geburtstag", "advent", "reihe", "etage", "woche", "monat", "jahrhundert",
    };

    /// <summary>
    /// Whether the full stop after a word belongs to the word and ends no sentence: after a day of the month or another ordinal of one or two figures,
    /// which Finnish and German write with a full stop ("12. toukokuuta 1950", "3. Mai", "3.5.1950"), and after a title before a name ("Dr. Müller").
    /// </summary>
    private static bool IsInside(string spoken, List<Token> tokens, int at, string gap, Tongue tongue)
    {
        if (gap.Trim() != ".")
        {
            return false;
        }

        var (word, next) = (tokens[at].Word, tokens[at + 1]);
        var nextStart = spoken[next.Start];

        if (word.Length <= 2 && word.All(char.IsAsciiDigit))
        {
            return char.IsLower(nextStart) || char.IsDigit(nextStart) || Tongues.IsMonth(next.Word, tongue) || tongue == Tongue.German && Counted.Contains(next.Word);
        }

        return Titles.Contains(word) && char.IsUpper(nextStart);
    }
}

/// <summary>Which sentence may stand alone on a page as a pull quote.</summary>
public static class Quotes
{
    public const int Shortest = 5;
    public const int Longest = 28;

    public static bool MayStandAlone(string sentence) => Words.Count(sentence) is >= Shortest and <= Longest;
}

/// <summary>A place on the family timeline. It is only taken from the sentence that names it.</summary>
public static class Places
{
    /// <returns>The place as the sentence writes it, or null when the sentence does not name it as up to four whole words, the first of them with a capital letter.</returns>
    public static string? Hold(string? place, string sentence)
    {
        var name = place?.Trim() ?? "";

        if (name.Length is 0 or > 60 || !char.IsUpper(name[0]) || name.Any(char.IsDigit) || Words.Count(name) is 0 or > 4)
        {
            return null;
        }

        var at = sentence.IndexOf(name, StringComparison.Ordinal);

        if (at < 0)
        {
            return null;
        }

        var end = at + name.Length;
        var isWhole = (at == 0 || !char.IsLetterOrDigit(sentence[at - 1])) && (end == sentence.Length || !char.IsLetterOrDigit(sentence[end]));
        return isWhole ? name : null;
    }
}
