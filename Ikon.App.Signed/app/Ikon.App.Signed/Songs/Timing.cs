/// <summary>A word of a song and the seconds between which it is heard.</summary>
public sealed record SungWord(string Text, double Start, double End);

/// <summary>A line of a song as it was sung.</summary>
/// <param name="From">The signatures that it comes from.</param>
public sealed record SungLine(IReadOnlyList<SungWord> Words, IReadOnlyList<string> From)
{
    [JsonIgnore]
    public string Text => string.Join(' ', Words.Select(w => w.Text));
}

/// <summary>Finds out when each word of a song is heard, from what a listener wrote down.</summary>
public static class Timing
{
    /// <summary>With fewer words heard than this, the singer sang something else.</summary>
    public const double Enough = 0.8;

    /// <summary>What a word that nobody heard lasts when there is nothing to go by.</summary>
    private const double UsualWord = 0.32;

    /// <param name="heard">The words that a listener wrote down, in order.</param>
    /// <returns>The lines with their times, and how many of their words were heard, from 0 to 1.</returns>
    public static (IReadOnlyList<SungLine> Lines, double Heard) Align(IReadOnlyList<Verse> lines, IReadOnlyList<SungWord> heard)
    {
        var words = lines.SelectMany((line, i) => line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => (Line: i, Text: w))).ToList();
        var match = Match([.. words.Select(w => LyricRules.Plain(w.Text))], [.. heard.Select(w => LyricRules.Plain(w.Text))]);
        var times = match.Select(at => at < 0 ? null : heard[at]).ToArray();
        var found = times.Count(t => t != null);
        var filled = Fill(times);
        var sung = lines.Select((line, i) => new SungLine([.. words.Select((w, k) => (w, k)).Where(x => x.w.Line == i).Select(x => new SungWord(x.w.Text, filled[x.k].Start, filled[x.k].End))], line.From)).ToList();
        return (sung, words.Count == 0 ? 0 : (double)found / words.Count);
    }

    /// <summary>The best way to lay the two lists beside each other without changing their order.</summary>
    /// <returns>For each word the place of the word that was heard, or -1.</returns>
    private static int[] Match(IReadOnlyList<string> words, IReadOnlyList<string> heard)
    {
        var best = new double[words.Count + 1, heard.Count + 1];

        for (var i = words.Count - 1; i >= 0; i--)
        {
            for (var j = heard.Count - 1; j >= 0; j--)
            {
                var together = Likeness(words[i], heard[j]);
                best[i, j] = Math.Max(Math.Max(best[i + 1, j], best[i, j + 1]), together == 0 ? 0 : together + best[i + 1, j + 1]);
            }
        }

        var match = Enumerable.Repeat(-1, words.Count).ToArray();

        for (int i = 0, j = 0; i < words.Count && j < heard.Count;)
        {
            var together = Likeness(words[i], heard[j]);

            if (together > 0 && best[i, j] <= together + best[i + 1, j + 1] + 1e-9)
            {
                match[i++] = j++;
            }
            else if (best[i + 1, j] >= best[i, j + 1])
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return match;
    }

    /// <returns>1 for the same word, less for one that was heard a little differently, and 0 for another word.</returns>
    private static double Likeness(string a, string b)
    {
        if (a == b)
        {
            return 1;
        }

        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }

        var row = Enumerable.Range(0, b.Length + 1).ToArray();

        for (var i = 1; i <= a.Length; i++)
        {
            var corner = row[0];
            row[0] = i;

            for (var j = 1; j <= b.Length; j++)
            {
                (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
            }
        }

        var alike = 1 - (double)row[^1] / Math.Max(a.Length, b.Length);
        return alike >= 0.5 ? alike * 0.9 : 0;
    }

    /// <summary>Spreads the words that weren't heard evenly between those that were.</summary>
    private static SungWord[] Fill(SungWord?[] times)
    {
        var filled = new SungWord[times.Length];
        var end = 0.0;

        for (var i = 0; i < times.Length; i++)
        {
            if (times[i] is { } known)
            {
                // Two words never begin in the wrong order, whatever the listener says
                var start = Math.Max(known.Start, i == 0 ? 0 : filled[i - 1].Start);
                filled[i] = known with { Start = start, End = Math.Max(start, known.End) };
                end = filled[i].End;
                continue;
            }

            var next = Array.FindIndex(times, i, t => t != null);
            var gap = (next < 0 ? times.Length : next) - i;
            var until = next < 0 ? end + gap * UsualWord : Math.Max(end, times[next]!.Start);
            var each = Math.Min(UsualWord * 2, (until - end) / gap);

            // What comes before the first word that was heard is sung just before it
            var from = i == 0 ? Math.Max(0, until - gap * each) : end;

            for (var k = 0; k < gap; k++)
            {
                filled[i + k] = new SungWord("", from + k * each, from + (k + 1) * each);
            }

            i += gap - 1;
            end = filled[i].End;
        }

        return filled;
    }
}
