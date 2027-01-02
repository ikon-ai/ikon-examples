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

/// <summary>Finds the passages that a question is most likely about, by the words they share (BM25). No model takes part.</summary>
public static partial class Search
{
    /// <summary>The most text that is given to a model for one question.</summary>
    public const int Budget = 14_000;

    public const int MostPassages = 14;

    /// <summary>A question is looked up by at most this many of its words, so that a long one costs no more than a short one.</summary>
    public const int MostTerms = 24;

    private const double K = 1.2;
    private const double B = 0.75;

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

    /// <summary>The passages for a question, the likeliest first. Empty when no passage shares a word with it: then there is nothing to ask a model about.</summary>
    public static IReadOnlyList<Passage> For(string question, IReadOnlyList<Indexed> shelf, int budget = Budget, int most = MostPassages)
    {
        var passages = shelf.SelectMany(d => d.Passages).ToList();
        var wanted = Terms(question).Distinct(StringComparer.Ordinal).Take(MostTerms).ToList();

        if (passages.Count == 0 || wanted.Count == 0)
        {
            return [];
        }

        var terms = shelf.SelectMany(d => d.Terms).ToList();
        var mean = terms.Average(t => (double)t.Count);
        var scores = new double[passages.Count];

        foreach (var term in wanted)
        {
            var counts = terms.Select(t => t.Count(w => w == term)).ToList();
            var holding = counts.Count(c => c > 0);

            if (holding == 0)
            {
                continue;
            }

            // A word that few passages hold says more than one that all of them hold
            var rarity = Math.Log(1 + ((passages.Count - holding + 0.5) / (holding + 0.5)));

            for (var i = 0; i < passages.Count; i++)
            {
                scores[i] += rarity * counts[i] * (K + 1) / (counts[i] + (K * (1 - B + (B * terms[i].Count / mean))));
            }
        }

        var picked = new List<Passage>();
        var chars = 0;

        // Equal scores keep the order of the documents, so the same question gets the same passages every time
        foreach (var i in Enumerable.Range(0, passages.Count).Where(i => scores[i] > 0).OrderByDescending(i => scores[i]).ThenBy(i => i))
        {
            if (picked.Count >= most || (picked.Count > 0 && chars + passages[i].Chars > budget))
            {
                break;
            }

            picked.Add(passages[i]);
            chars += passages[i].Chars;
        }

        return picked;
    }
}
