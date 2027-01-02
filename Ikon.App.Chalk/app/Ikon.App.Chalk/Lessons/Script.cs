/// <summary>What the teacher's hand does at a word.</summary>
public enum Act
{
    /// <summary>Draws a part that is not on the board yet.</summary>
    Draw = 0,

    /// <summary>Draws a ring round a part that is there already.</summary>
    Point = 1,

    /// <summary>Moves a knob to a value.</summary>
    Turn = 2,
}

/// <param name="Word">The word it happens at, by its place in the text.</param>
public sealed record Mark(int Word, Act Act, string Target, double Value = 0);

/// <summary>The teacher's words with the marks taken out, and what the hand does at which word.</summary>
/// <param name="End">The numbers when the teacher has said it all.</param>
/// <param name="Shown">The parts that are on the board by then.</param>
public sealed partial record Script(string Text, IReadOnlyList<Mark> Marks, IReadOnlyDictionary<string, double> End, IReadOnlySet<string> Shown)
{
    /// <summary>The words as the timing counts them. Scripts without spaces count each letter.</summary>
    public IReadOnlyList<string> Words => WordsOf(Text);

    public static IReadOnlyList<string> WordsOf(string text) => [.. Pieces().Matches(text).Select(m => m.Value)];

    /// <param name="say">The words with marks such as [beam], [left=4] and {tilt} in them.</param>
    /// <param name="numbers">The numbers on the board before this.</param>
    /// <param name="shown">The parts on the board before this.</param>
    public static Script Read(string say, Scene scene, IReadOnlyDictionary<string, double> numbers, IEnumerable<string> shown)
    {
        var (text, marks) = (new StringBuilder(), new List<Mark>());
        var now = new Dictionary<string, double>(numbers);
        var drawn = shown.ToHashSet();
        var at = 0;

        foreach (Match found in Marked().Matches(say))
        {
            text.Append(say, at, found.Index - at);
            at = found.Index + found.Length;
            var word = WordsOf(text.ToString()).Count;

            if (found.Groups["number"].Success)
            {
                text.Append(NumberAt(found.Groups["number"].Value, scene, now));
            }
            else if (found.Groups["value"].Success)
            {
                if (scene.Knobs.FirstOrDefault(k => k.Name == found.Groups["knob"].Value) is { } knob && double.TryParse(found.Groups["value"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    now[knob.Name] = knob.Snap(value);
                    marks.Add(new Mark(word, Act.Turn, knob.Name, now[knob.Name]));
                }
            }
            else if (scene.Parts.Contains(found.Groups["part"].Value))
            {
                var part = found.Groups["part"].Value;
                marks.Add(new Mark(word, drawn.Add(part) ? Act.Draw : Act.Point, part));
            }
        }

        text.Append(say, at, say.Length - at);

        // What the teacher says nothing about is drawn first, so that nothing is missing when the words refer to it
        var silent = scene.Parts.Where(p => !scene.Later.Contains(p) && drawn.Add(p)).Select(p => new Mark(0, Act.Draw, p));
        return new Script(Spaces().Replace(text.ToString(), " ").Replace(" .", ".").Replace(" ,", ",").Trim(), [.. silent, .. marks], now, drawn);
    }

    private static string NumberAt(string name, Scene scene, Dictionary<string, double> now)
    {
        var all = scene.Work(now);
        return all.TryGetValue(name, out var value) && double.IsFinite(value) ? Spoken(value) : "";
    }

    /// <summary>A number with no more figures than somebody would say aloud.</summary>
    public static string Spoken(double value)
    {
        var size = Math.Abs(value);
        var rounded = size >= 100 ? Math.Round(value) : size >= 10 ? Math.Round(value, 1) : Math.Round(value, 2);
        return (rounded == 0 ? 0 : rounded).ToString("0.##", CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"\[(?:(?<knob>[A-Za-z_]\w*)\s*=\s*(?<value>-?[\d.]+)|(?<part>\w+)|[^\]]*)\]|\{(?<number>\w+)[^}]*\}")]
    private static partial Regex Marked();

    [GeneratedRegex(@"[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsThai}]|[^\s\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsThai}]+")]
    private static partial Regex Pieces();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
