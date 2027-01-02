/// <summary>A stretch of a text, from Start up to End.</summary>
public readonly record struct Span(int Start, int End);

/// <summary>One place where two texts differ: the words that went and the words that came. Either may be empty.</summary>
public sealed record Hunk(string Old, string New);

/// <summary>The difference between two texts, word by word.</summary>
/// <param name="Removed">The stretches of the old text that are not in the new one.</param>
/// <param name="Added">The stretches of the new text that are not in the old one.</param>
/// <param name="IsCoarse">The texts were too long to compare word by word, so everything between their common beginning and end counts as changed.</param>
public sealed record WordDiff(IReadOnlyList<Span> Removed, IReadOnlyList<Span> Added, IReadOnlyList<Hunk> Hunks, bool IsCoarse = false)
{
    public string OldWords => string.Join(" ", Hunks.Select(h => h.Old).Where(w => w.Length > 0));

    public string NewWords => string.Join(" ", Hunks.Select(h => h.New).Where(w => w.Length > 0));
}

/// <summary>Compares two texts word by word. Gaps do not count, and neither does the kind of quote mark or dash.</summary>
public static partial class Words
{
    /// <summary>Two clauses with more cells than this in their table are compared coarsely. It bounds the memory of one comparison to a few megabytes.</summary>
    public const int LargestTable = 4_000_000;

    // A word with what may stand inside it ("Buyer's", "1,200.50"), or one mark. An emoji or a ticked box is two code units and one mark
    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’.,][\p{L}\p{N}]+)*|[\uD800-\uDBFF][\uDC00-\uDFFF]|[^\s\p{L}\p{N}]", RegexOptions.None, Clauses.PatternTime)]
    private static partial Regex Token { get; }

    public readonly record struct Piece(int Start, int End, string Key);

    public static List<Piece> Pieces(string text) => [.. Token.Matches(text).Select(m => new Piece(m.Index, m.Index + m.Length, Plain.Chars(m.Value)))];

    public static WordDiff Diff(string before, string after, int largestTable = LargestTable)
    {
        var (a, b) = (Pieces(before), Pieces(after));
        var (head, tailA, tailB) = (0, a.Count, b.Count);

        while (head < tailA && head < tailB && a[head].Key == b[head].Key)
        {
            head++;
        }

        while (tailA > head && tailB > head && a[tailA - 1].Key == b[tailB - 1].Key)
        {
            tailA--;
            tailB--;
        }

        var (n, m) = (tailA - head, tailB - head);
        var (keepA, keepB) = (new bool[a.Count], new bool[b.Count]);
        Array.Fill(keepA, true, 0, head);
        Array.Fill(keepB, true, 0, head);
        Array.Fill(keepA, true, tailA, a.Count - tailA);
        Array.Fill(keepB, true, tailB, b.Count - tailB);
        var isCoarse = (long)n * m > largestTable;

        if (!isCoarse && n > 0 && m > 0)
        {
            // The longest run of words that both have in the same order stays; the rest went or came
            var table = new ushort[n + 1, m + 1];

            for (var i = n - 1; i >= 0; i--)
            {
                for (var j = m - 1; j >= 0; j--)
                {
                    table[i, j] = a[head + i].Key == b[head + j].Key ? (ushort)(table[i + 1, j + 1] + 1) : Math.Max(table[i + 1, j], table[i, j + 1]);
                }
            }

            for (var (i, j) = (0, 0); i < n && j < m;)
            {
                if (a[head + i].Key == b[head + j].Key)
                {
                    keepA[head + i++] = true;
                    keepB[head + j++] = true;
                }
                else if (table[i + 1, j] >= table[i, j + 1])
                {
                    i++;
                }
                else
                {
                    j++;
                }
            }
        }

        var hunks = new List<Hunk>();
        var (removed, added) = (new List<Span>(), new List<Span>());

        for (var (i, j) = (0, 0); i < a.Count || j < b.Count;)
        {
            if (i < a.Count && j < b.Count && keepA[i] && keepB[j])
            {
                i++;
                j++;
                continue;
            }

            var (fromA, fromB) = (i, j);

            while (i < a.Count && !keepA[i])
            {
                i++;
            }

            while (j < b.Count && !keepB[j])
            {
                j++;
            }

            var gone = i > fromA ? new Span(a[fromA].Start, a[i - 1].End) : default;
            var come = j > fromB ? new Span(b[fromB].Start, b[j - 1].End) : default;

            if (i > fromA)
            {
                removed.Add(gone);
            }

            if (j > fromB)
            {
                added.Add(come);
            }

            hunks.Add(new Hunk(before[gone.Start..gone.End], after[come.Start..come.End]));
        }

        return new WordDiff(removed, added, hunks, isCoarse);
    }
}
