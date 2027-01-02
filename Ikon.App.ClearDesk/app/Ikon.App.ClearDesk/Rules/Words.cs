/// <summary>A sentence of a text, with where it stands.</summary>
public readonly record struct Stretch(int Start, int End);

/// <summary>Plain work on words: stems, sentences, and text made safe to keep and show.</summary>
public static class Words
{
    // Words that say nothing about what a sentence is about
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "and", "or", "but", "if", "of", "to", "in", "on", "at", "by", "for", "with", "from", "as", "is", "are", "was", "were", "be", "been", "it", "its", "this", "that", "these", "those",
        "i", "we", "you", "he", "she", "they", "me", "us", "my", "our", "your", "their", "them", "his", "her", "do", "does", "did", "have", "has", "had", "will", "would", "can", "could", "should", "shall", "may",
        "might", "must", "not", "no", "yes", "so", "then", "than", "there", "here", "what", "which", "who", "when", "where", "how", "why", "all", "any", "some", "just", "also", "very", "please", "thanks",
        "thank", "hi", "hello", "dear", "regards", "best", "kind", "about", "up", "out", "into", "over", "am", "re", "get", "got", "let", "know", "still", "now", "again", "more",
        "i'll", "i'd", "i'm", "i've", "we'll", "we'd", "we're", "we've", "don't", "doesn't", "didn't", "can't", "won't", "isn't", "aren't", "it's", "that's", "there's", "you're", "you've", "let's",
        "need", "like", "want", "think", "make", "makes", "made", "take", "see", "look", "come", "going", "way", "well", "soon", "possible", "right", "away", "back", "through", "whether", "actually", "really",
        "quite", "both", "either", "each", "other", "such", "much", "many", "most", "few", "same", "own", "too", "only", "even", "though", "however", "because", "while", "before", "after", "until", "since",
        "between", "around", "against", "during", "without", "within", "per", "via", "yet", "already", "ever", "never", "always", "often", "sure", "able", "bit", "lot", "thing", "things", "something", "anything",
        "nothing", "everything", "someone", "anyone", "time", "times", "indeed", "also", "first", "rather", "might", "seem", "seems",
    };

    /// <summary>"Deliveries", "delivered" and "delivery" are one word.</summary>
    public static string Stem(string word)
    {
        if (word.Length > 4 && (word.EndsWith("ies", StringComparison.Ordinal) || word.EndsWith("ied", StringComparison.Ordinal)))
        {
            word = word[..^3] + "y";
        }

        // "boxes" is "box", but "rates" is "rate": after any other letter only the "s" goes, and the "e" is dealt with below for both
        var isSibilant = word.EndsWith("sses", StringComparison.Ordinal) || word.EndsWith("shes", StringComparison.Ordinal) || word.EndsWith("ches", StringComparison.Ordinal) || word.EndsWith("xes", StringComparison.Ordinal) || word.EndsWith("zes", StringComparison.Ordinal);

        foreach (var ending in (string[])["ing", "ed", isSibilant ? "es" : "s"])
        {
            if (word.Length >= ending.Length + 3 && word.EndsWith(ending, StringComparison.Ordinal) && !(ending == "s" && (word.EndsWith("ss", StringComparison.Ordinal) || word.EndsWith("us", StringComparison.Ordinal))))
            {
                word = word[..^ending.Length];
                break;
            }
        }

        return (word.Length > 2 && word[^1] == 'e') || (word.Length > 4 && word[^1] == 'y') ? word[..^1] : word;
    }

    /// <summary>The words of a text in small letters, in order. Read in one pass, with no pattern.</summary>
    public static IEnumerable<string> Of(string text)
    {
        var start = -1;

        for (var i = 0; i <= text.Length; i++)
        {
            var isIn = i < text.Length && (char.IsLetterOrDigit(text[i]) || (text[i] is '\'' or '\u2019' && start >= 0 && i + 1 < text.Length && char.IsLetter(text[i + 1])));

            if (isIn && start < 0)
            {
                start = i;
            }
            else if (!isIn && start >= 0)
            {
                yield return text[start..i].ToLowerInvariant().Replace('\u2019', '\'');
                start = -1;
            }
        }
    }

    /// <summary>The stems of the words that say what a text is about.</summary>
    public static HashSet<string> Content(string text) => Of(text).Where(w => w.Length > 2 && !Common.Contains(w) && !char.IsDigit(w[0])).Select(Stem).ToHashSet(StringComparer.Ordinal);

    /// <summary>Where the sentences of a text stand. A line break ends one, and so does a full stop, a question mark or an exclamation mark before a gap. A dot inside a number, an address or "e.g." does not.</summary>
    public static List<Stretch> Sentences(string text)
    {
        var found = new List<Stretch>();
        var start = 0;

        void Close(int end)
        {
            var (from, to) = (start, end);

            while (from < to && char.IsWhiteSpace(text[from]))
            {
                from++;
            }

            while (to > from && char.IsWhiteSpace(text[to - 1]))
            {
                to--;
            }

            if (to > from)
            {
                found.Add(new Stretch(from, to));
            }

            start = end;
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (c == '\n')
            {
                if (!IsWrap(text, i))
                {
                    Close(i);
                }
            }
            else if (c is '?' or '!' || (c == '.' && !IsInsideWord(text, i)))
            {
                var next = i + 1;

                while (next < text.Length && text[next] is '.' or '?' or '!' or '"' or '\u201D' or ')')
                {
                    next++;
                }

                if (next >= text.Length || char.IsWhiteSpace(text[next]))
                {
                    Close(next);
                    i = next - 1;
                }
            }
        }

        Close(text.Length);
        return found;
    }

    // Plain mail is broken into lines of 72 to 78 characters, in the middle of a sentence. A line break after a line of about that length, with words straight after it, is such a break
    private static bool IsWrap(string text, int at)
    {
        var start = at;

        while (start > 0 && text[start - 1] != '\n')
        {
            start--;
        }

        if (at - start is < 55 or > 80 || at + 1 >= text.Length || text[at - 1] is '.' or '!' or '?' or ':' or ';')
        {
            return false;
        }

        // An empty line, a list item or a quoted line after it begins something new
        var next = text[at + 1];
        return !char.IsWhiteSpace(next) && next is not ('-' or '*' or '\u2022' or '>' or '|') && !(char.IsAsciiDigit(next) && at + 2 < text.Length && text[at + 2] is '.' or ')');
    }

    /// <summary>A sentence as it is read: a line break inside it is a gap. The text is as long as the stretch, so a place in it is the same place in the message.</summary>
    public static string Said(string text, Stretch at) => text[at.Start..at.End].Replace('\n', ' ');

    // "Mr. Berg", "e.g. this", "J. Berg" and "3.5" are no ends of a sentence
    private static bool IsInsideWord(string text, int dot)
    {
        if (dot + 1 < text.Length && !char.IsWhiteSpace(text[dot + 1]) && text[dot + 1] is not ('"' or '\u201D' or ')'))
        {
            return true;
        }

        var start = dot;

        while (start > 0 && char.IsLetter(text[start - 1]))
        {
            start--;
        }

        var word = text[start..dot];
        return word is "Mr" or "Mrs" or "Ms" or "Dr" or "Prof" or "St" or "No" or "no" or "vs" or "etc" or "approx" or "incl" or "excl" or "Inc" or "Ltd" or "Co" or "e.g" or "i.e" or "g" or "e"
            || (word.Length == 1 && char.IsUpper(word[0]));
    }

    /// <summary>Text as it is kept and shown: no control characters but line breaks and tabs, no lone half of a character pair, and none of the characters that are not drawn at all
    /// (a soft hyphen, the joiners, the marks that turn the direction of writing around, the "tag" letters). What a person can't see on the page does not reach a model either.</summary>
    public static string Clean(string text)
    {
        StringBuilder? clean = null;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var isPair = char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
            var category = isPair ? System.Globalization.CharUnicodeInfo.GetUnicodeCategory(char.ConvertToUtf32(c, text[i + 1])) : char.GetUnicodeCategory(c);
            var isBad = (category == System.Globalization.UnicodeCategory.Control && c is not ('\n' or '\t')) || category == System.Globalization.UnicodeCategory.Format || (char.IsSurrogate(c) && !isPair);

            if (isBad)
            {
                clean ??= new StringBuilder(text, 0, i, text.Length);
            }
            else
            {
                clean?.Append(c);

                if (isPair)
                {
                    clean?.Append(text[i + 1]);
                }
            }

            i += isPair ? 1 : 0;
        }

        return clean?.ToString() ?? text;
    }

    /// <summary>Text as it is compared with a pattern: letters that are drawn alike in another width or style are the plain ones, accents and marks that are not drawn are gone, and everything is in small letters.
    /// "Ｉｇｎｏｒｅ" and "ig\u00ADnore" are "ignore".</summary>
    public static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);

        foreach (var rune in Clean(text).Normalize(NormalizationForm.FormKD).EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is not (System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.EnclosingMark or System.Globalization.UnicodeCategory.Format))
            {
                folded.Append(Rune.ToLowerInvariant(rune).ToString());
            }
        }

        return folded.ToString();
    }

    /// <summary>One line of text: cleaned, with every gap a single space.</summary>
    public static string Line(string text, int most)
    {
        var line = new StringBuilder(Math.Min(text.Length, most));
        var isGap = false;

        foreach (var c in Clean(text.Length > most * 4 ? text[..(most * 4)] : text))
        {
            if (char.IsWhiteSpace(c))
            {
                isGap = line.Length > 0;
                continue;
            }

            if (isGap)
            {
                line.Append(' ');
                isGap = false;
            }

            line.Append(c);
        }

        return Cut(line.ToString(), most);
    }

    /// <summary>The beginning of a text, cut between two characters and never inside one: an emoji is two code units, and half of one can't be saved.</summary>
    public static string Cut(string text, int most) => text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)].TrimEnd();
}
