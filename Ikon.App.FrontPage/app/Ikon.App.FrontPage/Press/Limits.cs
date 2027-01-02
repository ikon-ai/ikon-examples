/// <summary>What a file cannot tell: the last part of every story. The desk writes these itself, from what it counted.</summary>
public static class Limits
{
    private const int FewRows = 30;
    private const int FewStretches = 6;
    private const int SmallGroup = 5;

    public static IReadOnlyList<string> Of(Sheet sheet, IReadOnlyList<Amount> amounts, Dim? time, IReadOnlyList<Dim> groups, IReadOnlyList<Finding> findings)
    {
        var limits = new List<string>();
        var rows = sheet.Rows.Count;

        if (rows < FewRows)
        {
            limits.Add($"The file has only {Count(rows, "row")}, so one unusual row moves every figure.");
        }

        if (time == null)
        {
            limits.Add(WhyNoTime(sheet));
        }
        else
        {
            AboutTime(sheet, time, limits);
        }

        foreach (var amount in amounts.Take(3))
        {
            var empty = sheet.Rows.Count(row => row[amount.Column] == null);

            if (empty > 0)
            {
                limits.Add($"{Count(empty, "row")} of {Print.Count(rows)} {(empty == 1 ? "has" : "have")} no {amount.Name}. {(empty == 1 ? "It counts" : "They count")} as nothing, not as zero.");
            }
        }

        foreach (var dim in groups.Take(2))
        {
            var sizes = sheet.Rows.Select(row => row[dim.Column]).OfType<string>().GroupBy(v => v, StringComparer.Ordinal).Select(g => (Label: g.Key, Rows: g.Count())).ToList();
            var small = sizes.Where(s => s.Rows < SmallGroup).OrderBy(s => s.Rows).ToList();

            // In a table with one row for each name, every group is one row, so a small group is nothing unusual there
            if (small.Count > 0 && sizes.Any(s => s.Rows > 1))
            {
                limits.Add($"{small[0].Label} has only {Count(small[0].Rows, "row")}{(small.Count > 1 ? $", and {Count(small.Count - 1, "other group")} of {dim.Name} {(small.Count == 2 ? "has" : "have")} fewer than {SmallGroup} too" : "")}: a figure for so small a group is not steady.");
            }
        }

        if (findings.FirstOrDefault(f => f.Kind == "link") is { } link)
        {
            limits.Add($"{link.Chart.XName} and {link.Chart.YName} move together. That does not show that one causes the other: something that the file does not hold may move both.");
        }

        var added = amounts.Where(a => a.Op == "sum").Select(a => a.Name).ToList();
        var averaged = amounts.Where(a => a.Op == "mean").Select(a => a.Name).ToList();

        if (added.Count + averaged.Count > 0)
        {
            var parts = new[] { added.Count > 0 ? $"adds up {Listed(added)}" : "", averaged.Count > 0 ? $"averages {Listed(averaged)}" : "" }.Where(p => p.Length > 0);
            limits.Add($"The desk {string.Join(" and ", parts)}. It chose that from the names of the columns and the numbers in them, and a wrong choice makes the totals meaningless.");
        }

        var used = findings.SelectMany(f => f.Facts).SelectMany(f => f.Working.Terms).SelectMany(t => t.From.Where.Select(w => w.Column).Append(t.From.Column).Append(t.From.Group?.Column ?? t.From.Column)).ToHashSet();
        var unused = sheet.Columns.Where((_, i) => !used.Contains(i)).Select(c => c.Name).ToList();

        if (unused.Count > 0)
        {
            limits.Add($"{(unused.Count == 1 ? "The column" : "The columns")} {Listed(unused)} {(unused.Count == 1 ? "plays" : "play")} no part in the story.");
        }

        var notes = sheet.Notes;

        if (notes.OtherSheets > 0)
        {
            limits.Add($"Only the first sheet of the workbook was read. It has {Count(notes.OtherSheets, "more sheet")}.");
        }

        if (notes.LinesAbove > 0)
        {
            limits.Add($"{Count(notes.LinesAbove, "line")} above the column names {(notes.LinesAbove == 1 ? "was" : "were")} not read.");
        }

        if (notes.TotalRows > 0)
        {
            limits.Add($"{Count(notes.TotalRows, "row")} called a total {(notes.TotalRows == 1 ? "was" : "were")} left out, so that nothing is counted twice.");
        }

        if (notes.CutCells > 0)
        {
            limits.Add($"{Count(notes.CutCells, "cell")} had more text than a cell may hold and {(notes.CutCells == 1 ? "was" : "were")} cut short.");
        }

        // Cells that could be read in more than one way, and which way they were read
        limits.AddRange(notes.Said ?? []);

        limits.Add("The file says what happened. It does not say why, and it says nothing about what comes next.");
        return limits;
    }

    /// <summary>Why nothing is told over time: the file has no dates, or its dates are all in one stretch, or they span more stretches than a chart shows.</summary>
    private static string WhyNoTime(Sheet sheet)
    {
        var column = sheet.Columns.Select((c, i) => (Column: c, Index: i)).FirstOrDefault(c => c.Column.Kind == Kind.Date);

        if (column.Column == null)
        {
            return "The file has no dates, so nothing here says how things changed over time.";
        }

        var years = sheet.Rows.Select(row => row[column.Index]).OfType<DateTime>().Select(d => d.Year).Distinct().Count();
        return years > 1
            ? $"The dates in {column.Column.Name} span {Print.Count(years)} years, more than a chart can show, so nothing here says how things changed over time."
            : $"The dates in {column.Column.Name} are all in one {Times.Word(column.Column.Grain)}, so nothing here says how things changed over time.";
    }

    private static void AboutTime(Sheet sheet, Dim time, List<string> limits)
    {
        var starts = sheet.Rows.Select(row => row[time.Column]).OfType<DateTime>().Select(d => Times.Start(d, time.Grain)).Distinct().Order().ToList();
        var word = Times.Word(time.Grain);

        if (starts.Count < FewStretches)
        {
            limits.Add($"{Count(starts.Count, word)} {(starts.Count == 1 ? "is" : "are")} too few to tell a trend from a coincidence.");
        }

        if (time.Grain is Grain.MonthOfYear or Grain.QuarterOfYear)
        {
            limits.Add($"The {word}s carry no year. The story reads them as one year, from its first {word} to its last.");
        }

        if (Desk.CoverOf(sheet, time) is { } cover)
        {
            var cut = new[] { cover.First, cover.Last }.OfType<string>().ToList();
            var ends = new[] { cover.First != null ? $"begin on {Times.Label(cover.From, Grain.Day)}" : "", cover.Last != null ? $"end on {Times.Label(cover.To, Grain.Day)}" : "" }.Where(e => e.Length > 0);
            limits.Add($"The rows {string.Join(" and ", ends)}, so {Listed(cut)} {(cut.Count == 1 ? $"is not a whole {word}" : $"are not whole {word}s")}. "
                + (cover.IsLeftOut ? $"{(cut.Count == 1 ? "It is" : "They are")} left out of what the story says about change over time." : $"A change to or from {(cut.Count == 1 ? "it" : "them")} says little."));
        }

        if (starts.Count == 0)
        {
            return;
        }

        if (time.Grain == Grain.Day)
        {
            // Days without rows are ordinary, so they are counted and not listed
            var days = (starts[^1] - starts[0]).Days + 1;

            if (days > starts.Count)
            {
                limits.Add($"{Count(days - starts.Count, "day")} between {Times.Label(starts[0], Grain.Day)} and {Times.Label(starts[^1], Grain.Day)} {(days - starts.Count == 1 ? "has" : "have")} no rows. The charts pass over them.");
            }

            return;
        }

        var have = starts.ToHashSet();
        var missing = new List<string>();

        for (var at = starts[0]; at < starts[^1] && missing.Count < 500; at = Times.Next(at, time.Grain))
        {
            if (!have.Contains(at))
            {
                missing.Add(Times.Said(Times.Label(at, time.Grain), time.Grain));
            }
        }

        if (missing.Count > 0)
        {
            limits.Add($"There are no rows for {Listed(missing)}. The charts leave a gap there, and no figure fills it in.");
        }
    }

    private static string Count(int count, string thing) => $"{Print.Count(count)} {thing}{(count == 1 ? "" : "s")}";

    /// <summary>Up to three names, and how many more there are.</summary>
    private static string Listed(IReadOnlyList<string> names)
    {
        var shown = names.Take(3).ToList();
        var more = names.Count - shown.Count;
        return more > 0 ? $"{string.Join(", ", shown)} and {Print.Count(more)} more"
            : shown.Count > 1 ? $"{string.Join(", ", shown.Take(shown.Count - 1))} and {shown[^1]}"
            : shown[0];
    }
}
