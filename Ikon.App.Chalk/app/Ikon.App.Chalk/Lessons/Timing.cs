/// <summary>A word as it was heard in the voice, in milliseconds from the start.</summary>
public readonly record struct Heard(string Text, int Start, int End);

/// <summary>What the browser does at a moment of the voice.</summary>
public readonly record struct Cue(int At, Act Act, string Target, double Value, int Length);

/// <summary>Finds the moment of every word, and from that the moment of every stroke.</summary>
public static class Timing
{
    // A hand that starts a little before the word looks as if it makes the word
    private const int Early = 180;
    private const int Shortest = 450;
    private const int Longest = 2600;

    /// <summary>When each word of the script is said.</summary>
    /// <param name="heard">What a speech recogniser heard in the voice. It writes some words in its own way, such as "4" for "four".</param>
    /// <param name="length">How long the voice is, in milliseconds.</param>
    /// <returns>A time for each word, never going back.</returns>
    public static int[] Align(IReadOnlyList<string> words, IReadOnlyList<Heard> heard, int length)
    {
        var said = heard.SelectMany(Pieces).ToList();
        var (n, m) = (words.Count, said.Count);
        var (left, right) = (words.Select(Plain).ToArray(), said.Select(h => Plain(h.Text)).ToArray());
        var cost = new double[n + 1, m + 1];

        for (var i = 0; i <= n; i++)
        {
            for (var j = 0; j <= m; j++)
            {
                cost[i, j] = i == 0 ? j : j == 0 ? i : Math.Min(cost[i - 1, j - 1] + Unlike(left[i - 1], right[j - 1]), Math.Min(cost[i - 1, j], cost[i, j - 1]) + 1);
            }
        }

        var times = new int?[n];

        for (var (i, j) = (n, m); i > 0 && j > 0;)
        {
            if (cost[i, j] == cost[i - 1, j - 1] + Unlike(left[i - 1], right[j - 1]))
            {
                // Two different words side by side say nothing about the time of the script's word
                times[i - 1] = Unlike(left[i - 1], right[j - 1]) < 1 ? said[j - 1].Start : null;
                (i, j) = (i - 1, j - 1);
            }
            else if (cost[i, j] == cost[i - 1, j] + 1)
            {
                i--;
            }
            else
            {
                j--;
            }
        }

        return Fill(words, times, length);
    }

    /// <summary>Gives the words that were not heard a time between their neighbours, by the length of the words.</summary>
    private static int[] Fill(IReadOnlyList<string> words, int?[] times, int length)
    {
        var filled = new int[words.Count];
        var (last, lastTime) = (-1, 0);

        for (var i = 0; i <= words.Count; i++)
        {
            var time = i == words.Count ? length : times[i];

            if (time == null)
            {
                continue;
            }

            var from = Math.Max(0, last);
            var letters = (double)Enumerable.Range(from, i - from).Sum(k => words[k].Length + 1);
            var before = 0;

            for (var k = from; k < i; k++)
            {
                filled[k] = last < 0 || k > last ? lastTime + (int)((Math.Max(lastTime, time.Value) - lastTime) * before / letters) : filled[k];
                before += words[k].Length + 1;
            }

            if (i < words.Count)
            {
                filled[i] = Math.Max(lastTime, time.Value);
                (last, lastTime) = (i, filled[i]);
            }
        }

        return filled;
    }

    private static IEnumerable<Heard> Pieces(Heard heard)
    {
        var pieces = Script.WordsOf(heard.Text);
        return pieces.Select((p, i) => new Heard(p, heard.Start + ((heard.End - heard.Start) * i / pieces.Count), heard.End));
    }

    private static string Plain(string word) => string.Concat(word.ToLowerInvariant().Normalize(NormalizationForm.FormKD).Where(char.IsLetterOrDigit));

    /// <returns>0 for the same word, 1 for words with nothing in common.</returns>
    private static double Unlike(string a, string b)
    {
        if (a == b)
        {
            return 0;
        }

        var shared = a.Zip(b).TakeWhile(p => p.First == p.Second).Count();
        return shared >= 2 && shared * 2 >= Math.Max(a.Length, b.Length) ? 0.5 : 1;
    }

    /// <summary>When the hand does what, so that it is busy while the teacher talks about the thing and done before the next one.</summary>
    /// <param name="times">When each word is said.</param>
    public static IReadOnlyList<Cue> Cues(Script script, IReadOnlyList<int> times, int length)
    {
        int When(int word) => times.Count == 0 ? 0 : word < times.Count ? Math.Max(0, times[word] - Early) : length;

        var cues = new List<Cue>();
        var marks = script.Marks;

        for (var i = 0; i < marks.Count;)
        {
            // Marks on the same word share the time until the next one
            var together = marks.Skip(i).TakeWhile(m => m.Word == marks[i].Word).ToList();
            var from = Math.Max(When(marks[i].Word), cues.Count > 0 ? cues[^1].At + cues[^1].Length : 0);
            var until = i + together.Count < marks.Count ? When(marks[i + together.Count].Word) : length;
            var each = Math.Clamp((until - from) * 9 / 10 / together.Count, Shortest, Longest);

            foreach (var mark in together)
            {
                cues.Add(new Cue(from, mark.Act, mark.Target, mark.Value, each));
                from += each;
            }

            i += together.Count;
        }

        return cues;
    }

    /// <summary>Where to go on after a stop: the start of the sentence that was being said.</summary>
    public static int SentenceStart(IReadOnlyList<string> words, IReadOnlyList<int> times, int stopped)
    {
        var start = 0;

        for (var i = 1; i < words.Count && times[i] <= stopped; i++)
        {
            if (words[i - 1][^1] is '.' or '?' or '!' or '。' or '？' or '！')
            {
                start = times[i];
            }
        }

        return Math.Max(0, start - Early);
    }
}
