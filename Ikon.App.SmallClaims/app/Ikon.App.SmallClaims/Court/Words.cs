/// <summary>What the rules need to know about a piece of text.</summary>
public static partial class Words
{
    public const int LongestCase = 160;
    public const int LongestStatement = 200;
    public const int LongestName = 16;

    /// <summary>A lawyer's or the judge's line. About ten seconds when spoken.</summary>
    public const int MostWordsInLine = 30;

    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "the", "and", "but", "for", "nor", "not", "you", "your", "yours", "she", "her", "his", "him", "they", "them", "their", "our", "ours", "who", "whom", "whose", "what", "which", "that", "this", "these", "those",
        "was", "were", "are", "been", "being", "have", "has", "had", "does", "did", "will", "would", "should", "could", "can", "may", "might", "must", "shall", "with", "without", "from", "into", "onto", "over", "under",
        "about", "than", "then", "there", "here", "when", "where", "why", "how", "all", "any", "some", "more", "most", "very", "just", "only", "also", "too", "its", "it's", "i'm", "i've", "don't", "didn't", "isn't", "wasn't",
        "because", "always", "never", "ever", "every", "again", "really", "honour", "court", "client", "jury", "judge", "say", "said", "says", "one", "out", "off", "let", "get", "got", "ask", "tell", "told", "yes", "well",
    };

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"[\p{L}\p{Nd}']+")]
    private static partial Regex Word();

    // A voice would read "*adjusts monocle*" and "(smirks)" aloud
    [GeneratedRegex(@"\*[^*]*\*|\([^)]*\)|\[[^\]]*\]")]
    private static partial Regex StageDirection();

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEnd();

    /// <summary>Text as a person may have typed or said it, made safe to keep: one line, no control characters, no longer than allowed.</summary>
    public static string Clean(string? text, int longest)
    {
        var kept = new string((text ?? "").Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray()).Replace('«', '"').Replace('»', '"');
        kept = Spaces().Replace(kept, " ").Trim();
        return kept.Length <= longest ? kept : kept[..longest].TrimEnd();
    }

    public static IReadOnlyList<string> All(string text) => [.. Word().Matches(text.ToLowerInvariant()).Select(m => m.Value.Trim('\''))];

    /// <summary>The words that say what a sentence is about, each cut down so that "slices" and "slice" are one.</summary>
    public static IReadOnlySet<string> Content(string text) =>
        All(text).Where(w => w.Length >= 3 && !Fillers.Contains(w)).Select(Stem).ToHashSet(StringComparer.Ordinal);

    private static string Stem(string word)
    {
        foreach (var ending in new[] { "ing", "ed", "es", "s" })
        {
            if (word.Length - ending.Length >= 3 && word.EndsWith(ending, StringComparison.Ordinal))
            {
                return word[..^ending.Length].TrimEnd('e');
            }
        }

        return word.Length > 3 ? word.TrimEnd('e') : word;
    }

    /// <returns>How much two sentences say the same, from 0 to 1.</returns>
    public static double Alike(string a, string b)
    {
        var (first, second) = (Content(a), Content(b));

        if (first.Count == 0 || second.Count == 0)
        {
            return 0;
        }

        var shared = first.Count(second.Contains);
        return shared / (double)(first.Count + second.Count - shared);
    }

    /// <summary>A line that a voice can say in about ten seconds: whole sentences while they fit, and no stage directions.</summary>
    public static string Line(string? text, int mostWords = MostWordsInLine)
    {
        var spoken = Clean(StageDirection().Replace(text ?? "", " ").Replace("…", ".").Replace("...", ".").Replace("*", ""), 600).Trim('"', ' ');
        var kept = new List<string>();
        var count = 0;

        foreach (var sentence in SentenceEnd().Split(spoken))
        {
            var words = sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (count + words.Length > mostWords)
            {
                if (kept.Count == 0)
                {
                    kept.Add(string.Join(' ', words.Take(mostWords)).TrimEnd(',', ';', ':', '-') + ".");
                }

                break;
            }

            kept.Add(sentence);
            count += words.Length;
        }

        return string.Join(' ', kept).Trim();
    }

    /// <returns>Whether a name stands in a text as a word of its own.</returns>
    public static bool Names(string text, string name) =>
        name.Trim().Length > 0 && Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{Nd}}]){Regex.Escape(name.Trim())}(?![\p{{L}}\p{{Nd}}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <returns>Whether a name stands in a text in the form that a language with cases gives it: with an ending of a few letters ("Kimin" for Kim), or with its last letters changed as well ("Pekan" for Pekka, "Matin" for Matti, "Anny" for Anna, "Marka" for Marek).</returns>
    public static bool NamesBent(string text, string name)
    {
        var plain = name.Trim().ToLowerInvariant();

        if (plain.Length < 3)
        {
            return false;
        }

        if (Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{Nd}}]){Regex.Escape(plain)}\p{{L}}{{0,5}}(?![\p{{L}}\p{{Nd}}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            return true;
        }

        // The form keeps all but the last two letters of the name, and at least three
        var kept = Math.Max(3, plain.Length - 2);
        return All(text).Any(word => word.Length >= kept && word.Length <= plain.Length + 5 && word.AsSpan(0, kept).SequenceEqual(plain.AsSpan(0, kept)));
    }

    /// <summary>Writes another name wherever a name stands as a word of its own.</summary>
    public static string Rename(string text, string from, string to) =>
        from.Trim().Length == 0 ? text : Regex.Replace(text, $@"(?<![\p{{L}}\p{{Nd}}]){Regex.Escape(from.Trim())}(?![\p{{L}}\p{{Nd}}])", _ => to, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool IsSameName(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
