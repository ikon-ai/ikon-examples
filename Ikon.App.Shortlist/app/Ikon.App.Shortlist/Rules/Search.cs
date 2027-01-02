/// <summary>A run of paragraphs that is looked up, and given to a model, as one piece.</summary>
/// <param name="First">Its first block.</param>
/// <param name="Last">Its last block.</param>
public sealed record Passage(Doc Doc, int First, int Last)
{
    public int Page => Doc.Blocks[First].Page;

    public string Text => string.Join("\n", Enumerable.Range(First, Last - First + 1).Select(i => Doc.Blocks[i].Text));

    public int Chars => Enumerable.Range(First, Last - First + 1).Sum(i => Doc.Blocks[i].Text.Length);
}

/// <summary>Cuts a document into passages. Every block is in exactly one, in order.</summary>
public static class Chunks
{
    /// <summary>A passage is closed once it has this many characters.</summary>
    public const int Enough = 700;

    /// <summary>No passage is longer than this, unless one block alone is.</summary>
    public const int Most = 1500;

    public static IReadOnlyList<Passage> Of(Doc doc)
    {
        var passages = new List<Passage>();
        var (first, chars) = (0, 0);

        void Close(int last)
        {
            if (last >= first)
            {
                passages.Add(new Passage(doc, first, last));
            }

            (first, chars) = (last + 1, 0);
        }

        for (var i = 0; i < doc.Blocks.Count; i++)
        {
            var block = doc.Blocks[i];

            // A heading begins a passage, so that it stays with the text under it. Headings that follow each other stay together
            if (i > first && ((block.IsHeading && !doc.Blocks[i - 1].IsHeading) || chars + block.Text.Length > Most))
            {
                Close(i - 1);
            }

            chars += block.Text.Length;

            // A passage does not end on a heading
            if (chars >= Enough && !block.IsHeading)
            {
                Close(i);
            }
        }

        Close(doc.Blocks.Count - 1);
        return passages;
    }
}

/// <summary>The words of a text as they are compared: without the common ones, each cut down to its stem.</summary>
public static partial class Search
{
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "the", "and", "for", "are", "but", "not", "you", "all", "any", "can", "her", "was", "one", "our", "out", "has", "have", "had", "how", "what", "when", "where", "which", "who", "whom", "why", "will",
        "with", "would", "should", "could", "shall", "may", "might", "must", "does", "did", "do", "is", "it", "its", "in", "on", "of", "to", "a", "an", "at", "as", "be", "by", "or", "if", "so", "we", "us", "me", "my",
        "i", "he", "she", "they", "them", "their", "this", "that", "these", "those", "there", "here", "from", "into", "about", "than", "then", "been", "being", "am", "were", "your", "get", "say", "says", "tell",
        "many", "much", "long", "often", "happen", "happens", "document", "documents",
    };

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word { get; }

    /// <summary>The words of a text that are worth looking for, each cut down to its stem.</summary>
    public static IEnumerable<string> Terms(string text) => Word.Matches(text).Select(m => m.Value.ToLowerInvariant()).Where(w => w.Length > 1 && !Common.Contains(w)).Select(Stem);

    /// <summary>"Deliveries", "delivered" and "delivery" are one word to the search.</summary>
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

        // "rate" and "rat(ed)", "notice" and "notic(ed)", whatever the length; "delivery" and "deliver(ed)", but "day" stays
        return (word.Length > 2 && word[^1] == 'e') || (word.Length > 4 && word[^1] == 'y') ? word[..^1] : word;
    }
}
