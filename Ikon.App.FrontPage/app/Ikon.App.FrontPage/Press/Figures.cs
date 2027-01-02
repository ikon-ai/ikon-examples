/// <summary>How a figure is written.</summary>
public enum Shape
{
    Number,
    Percent,
    Times,
    Count,
    Link,
}

/// <summary>What a figure claims besides its size. A sentence around it may not say the opposite.</summary>
public enum Says
{
    Plain,
    Up,
    Down,
    Top,
    Bottom,
}

/// <summary>Only the rows where the column has this value. For a date column the value is the label of a stretch of time, such as "Mar 2025".</summary>
public sealed record Filter(int Column, string Is, Grain Grain = Grain.Day);

/// <summary>One number taken straight from rows: the rows that pass every filter, and what is done with one column of them.</summary>
/// <param name="Op">"sum", "mean", "median", "count", "max" or "min". "count" counts the rows whose cell is not empty.</param>
/// <param name="Group">When set, the rows are first put in groups by this column, Op is taken of each group, and Across is taken of the groups' results.</param>
/// <param name="Across">"median", "mean" or "count".</param>
public sealed record Measure(string Op, int Column, IReadOnlyList<Filter> Where, Filter? Group = null, string Across = "");

/// <summary>A number in a figure's working, with its name and the rows it is taken from.</summary>
public sealed record Term(string Name, double Value, string Text, Measure From);

/// <summary>How a figure follows from rows.</summary>
/// <param name="Op">"is" (the one term), "minus" (first − second), "change" (first − second, as a share of the size of the second without its sign), "share" (first ÷ second), "times" (first ÷ second) or "link" (how closely the two terms' columns move together, row by row).</param>
public sealed record Working(string Op, IReadOnlyList<Term> Terms);

/// <summary>A figure that a sentence may carry.</summary>
/// <param name="Key">How a draft names it, such as "b.change".</param>
/// <param name="Name">What it is, in words, for the model and for the slip that shows its working.</param>
/// <param name="Text">The figure as it is printed. A fall is printed without its minus sign: the sentence has to say that it is one.</param>
/// <param name="Marks">The labels of its finding's chart that light up while a sentence with this figure is read.</param>
/// <param name="Also">Top or Bottom for a figure whose Says holds something else but which is also about an extreme. The biggest step is a rise or a fall, and also the biggest. The share of rows that gave the best score is also about the highest score.</param>
public sealed record Fact(string Key, string Name, double Value, string Text, Shape Shape, Says Says, IReadOnlyList<string> Marks, Working Working, Says Also = Says.Plain);

/// <summary>Stretches of time and their labels.</summary>
public static class Times
{
    private static readonly string[] Short = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    private static readonly string[] Long = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    public static DateTime Start(DateTime date, Grain grain) => grain switch
    {
        Grain.Day or Grain.Week => date.Date,
        Grain.Month or Grain.MonthOfYear => new DateTime(date.Year, date.Month, 1),
        Grain.Quarter or Grain.QuarterOfYear => new DateTime(date.Year, (date.Month - 1) / 3 * 3 + 1, 1),
        _ => new DateTime(date.Year, 1, 1),
    };

    public static DateTime Next(DateTime start, Grain grain) => grain switch
    {
        Grain.Day => start.AddDays(1),
        Grain.Week => start.AddDays(7),
        Grain.Month or Grain.MonthOfYear => start.AddMonths(1),
        Grain.Quarter or Grain.QuarterOfYear => start.AddMonths(3),
        _ => start.AddYears(1),
    };

    public static string Label(DateTime date, Grain grain) => grain switch
    {
        Grain.Day or Grain.Week => $"{date.Day} {Short[date.Month - 1]} {date.Year}",
        Grain.Month => $"{Short[date.Month - 1]} {date.Year}",
        Grain.MonthOfYear => Long[date.Month - 1],
        Grain.Quarter => $"Q{(date.Month - 1) / 3 + 1} {date.Year}",
        Grain.QuarterOfYear => $"Q{(date.Month - 1) / 3 + 1}",
        _ => date.Year.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>What one stretch is called: "month", "day".</summary>
    public static string Word(Grain grain) => grain switch
    {
        Grain.Day => "day",
        Grain.Week => "week",
        Grain.Month or Grain.MonthOfYear => "month",
        Grain.Quarter or Grain.QuarterOfYear => "quarter",
        _ => "year",
    };

    /// <summary>A stretch as a sentence names it after "in", "from" or "to": a day is "on 3 Mar 2025" to a reader, and a week is known by the date in the file, so it is "the week of 3 Mar 2025".</summary>
    public static string Said(string label, Grain grain) => grain == Grain.Week ? $"the week of {label}" : label;

    /// <summary>The label of a month with its name in full, "December 2025" for "Dec 2025", or null for a label that is no such month.</summary>
    public static string? LongMonth(string label) =>
        label.Length == 8 && label[3] == ' ' && Array.IndexOf(Short, label[..3]) is >= 0 and var month && label[4..].All(char.IsAsciiDigit) ? $"{Long[month]} {label[4..]}" : null;

    /// <summary>Which month a word names, from 1, or 0: "Dec", "December". As a label spells it, with a capital, so that "may" is not a month.</summary>
    public static int MonthOf(string word) => Math.Max(Array.IndexOf(Short, word), Array.IndexOf(Long, word)) + 1;

    /// <summary>The month that a label of a month stands for, "Dec 2025" or "December", and its year, or 0 for a month without one. Null for any other label.</summary>
    public static (int Month, int Year)? MonthOfLabel(string label) =>
        MonthOf(label) is > 0 and var alone ? (alone, 0)
        : LongMonth(label) != null ? (MonthOf(label[..3]), int.Parse(label[4..], CultureInfo.InvariantCulture))
        : null;

    /// <summary>Whether dates come at even steps: always as many days apart, or on the same day of the month and always as many months apart.</summary>
    public static bool IsRegular(IEnumerable<DateTime> dates)
    {
        var sorted = dates.Select(d => d.Date).Distinct().Order().ToList();

        if (sorted.Count < 3)
        {
            return false;
        }

        var steps = sorted.Zip(sorted.Skip(1)).ToList();
        return steps.Select(s => (s.Second - s.First).Days).Distinct().Count() == 1
            || sorted.All(d => d.Day == sorted[0].Day) && steps.Select(s => (s.Second.Year - s.First.Year) * 12 + s.Second.Month - s.First.Month).Distinct().Count() == 1;
    }

    /// <summary>
    /// What dates that look like days really stand for, or null when they are days. A workbook keeps "Jan 25" as 1 January, so dates that are all the first or all the last
    /// day of a month are months (or quarters, or years), and dates that are seven days apart are weeks.
    /// </summary>
    /// <returns>The stretch, and why, in words that fit after "The dates in X are".</returns>
    public static (Grain Grain, string Why)? StretchOf(IReadOnlyList<DateTime> all)
    {
        var dates = all.Select(d => d.Date).Distinct().Order().ToList();

        if (dates.Count < 2)
        {
            return null;
        }

        var isFirst = dates.All(d => d.Day == 1);
        var isLast = dates.All(d => d.Day == DateTime.DaysInMonth(d.Year, d.Month));

        if (isFirst || isLast)
        {
            var why = $"all the {(isFirst ? "first" : "last")} day of a month";
            var months = dates.Select(d => d.Month).Distinct().ToList();
            return months.Count == 1 && months[0] == (isFirst ? 1 : 12) ? (Grain.Year, why)
                : dates.Count >= 3 && months.Count >= 2 && months.All(m => m % 3 == (isFirst ? 1 : 0)) ? (Grain.Quarter, why)
                : (Grain.Month, why);
        }

        var steps = dates.Zip(dates.Skip(1)).Select(s => (s.Second - s.First).Days).ToList();
        return dates.Count >= 3 && steps.Min() == 7 && steps.All(s => s % 7 == 0) ? (Grain.Week, "seven days apart") : null;
    }
}

/// <summary>Takes a figure from the rows again, by its working alone. A figure that does not come out the same is never offered to a story.</summary>
public static class Proofs
{
    /// <summary>The text of a cell as a filter compares it and as a chart labels it.</summary>
    public static string Label(object? cell, Grain grain) => cell switch
    {
        null => "",
        DateTime date => Times.Label(date, grain),
        double number => number.ToString("0.############", CultureInfo.InvariantCulture),
        _ => (string)cell,
    };

    public static bool Passes(object?[] row, IReadOnlyList<Filter> where) => where.All(f => f.Column < row.Length && row[f.Column] != null && string.Equals(Label(row[f.Column], f.Grain), f.Is, StringComparison.Ordinal));

    /// <summary>The rows that a measure is taken from, with their place among the rows that were kept, counted from 0. <see cref="Sheet.Lines"/> has the row of the file for each.</summary>
    public static IEnumerable<(int Index, object?[] Row)> RowsOf(Sheet sheet, Measure measure) =>
        sheet.Rows.Select((row, index) => (index, row)).Where(r => Passes(r.row, measure.Where) && (measure.Op == "count" ? r.row[measure.Column] != null : r.row[measure.Column] is double) && (measure.Group == null || r.row[measure.Group.Column] != null));

    public static double Take(Sheet sheet, Measure measure)
    {
        var rows = RowsOf(sheet, measure).Select(r => r.Row);

        if (measure.Group is not { } group)
        {
            return Take(measure.Op, rows, measure.Column);
        }

        var groups = rows.GroupBy(row => Label(row[group.Column], group.Grain), StringComparer.Ordinal).Select(g => Take(measure.Op, g, measure.Column)).ToList();
        return measure.Across switch
        {
            "median" => Median(groups),
            "mean" => groups.Count == 0 ? double.NaN : groups.Sum() / groups.Count,
            "count" => groups.Count,
            _ => double.NaN,
        };
    }

    public static double Take(Sheet sheet, Working working)
    {
        if (working.Op == "link")
        {
            var x = working.Terms[0].From;
            var y = working.Terms[1].From;
            var pairs = sheet.Rows.Where(row => Passes(row, x.Where) && row[x.Column] is double && row[y.Column] is double).Select(row => ((double)row[x.Column]!, (double)row[y.Column]!)).ToList();
            return Link(pairs);
        }

        var terms = working.Terms.Select(t => Take(sheet, t.From)).ToList();
        return working.Op switch
        {
            "is" => terms[0],
            "minus" => terms[0] - terms[1],
            "change" => (terms[0] - terms[1]) / Math.Abs(terms[1]),
            "share" or "times" => terms[0] / terms[1],
            _ => double.NaN,
        };
    }

    /// <summary>Whether the figure and every number in its working come out of the rows again as they are written.</summary>
    public static bool Holds(Sheet sheet, Fact fact) =>
        Same(Take(sheet, fact.Working), fact.Value) && (fact.Working.Op == "link" || fact.Working.Terms.All(t => Same(Take(sheet, t.From), t.Value)));

    public static bool Same(double a, double b) => double.IsFinite(a) && double.IsFinite(b) && Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));

    public static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            return double.NaN;
        }

        var sorted = values.Order().ToList();
        return (sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2;
    }

    /// <summary>Pearson's r: 1 when two columns rise together in a straight line, -1 when one falls as the other rises, 0 when no straight line links them.</summary>
    public static double Link(IReadOnlyList<(double X, double Y)> pairs)
    {
        if (pairs.Count < 3)
        {
            return double.NaN;
        }

        var meanX = pairs.Sum(p => p.X) / pairs.Count;
        var meanY = pairs.Sum(p => p.Y) / pairs.Count;
        var xy = pairs.Sum(p => (p.X - meanX) * (p.Y - meanY));
        var xx = pairs.Sum(p => (p.X - meanX) * (p.X - meanX));
        var yy = pairs.Sum(p => (p.Y - meanY) * (p.Y - meanY));
        return xx <= 0 || yy <= 0 ? double.NaN : xy / Math.Sqrt(xx * yy);
    }

    private static double Take(string op, IEnumerable<object?[]> rows, int column)
    {
        if (op == "count")
        {
            return rows.Count();
        }

        var values = rows.Select(row => (double)row[column]!).ToList();

        if (values.Count == 0)
        {
            return op == "sum" ? 0 : double.NaN;
        }

        return op switch
        {
            "sum" => values.Sum(),
            "mean" => values.Sum() / values.Count,
            "median" => Median(values),
            "max" => values.Max(),
            "min" => values.Min(),
            _ => double.NaN,
        };
    }
}

/// <summary>How figures are printed, the same on every machine.</summary>
public static class Print
{
    private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

    /// <summary>
    /// An amount with its sign of money or percent sign. Millions, billions and amounts under 10 have at most two decimals, amounts from 10 have at most one, and amounts from 100 have none.
    /// An amount under 0.01 has two digits that count, so that a rate of 0.0034 is not printed as 0.
    /// </summary>
    public static string Number(double value, string unit = "")
    {
        var size = Math.Abs(value);
        var text = size >= 1_000_000_000 ? $"{(size / 1_000_000_000).ToString("0.##", Plain)} billion"
            : size >= 1_000_000 ? $"{(size / 1_000_000).ToString("0.##", Plain)} million"
            : size >= 100 || size == Math.Floor(size) ? size.ToString("#,##0", Plain)
            : size >= 10 ? size.ToString("0.#", Plain)
            : size >= 0.01 ? size.ToString("0.##", Plain)
            : TwoDigits(size);
        var signed = unit == "%" ? $"{text}%" : unit.Length > 0 ? $"{unit}{text}" : text;
        return value < 0 && text.Any(c => c is > '0' and <= '9') ? $"−{signed}" : signed;
    }

    /// <summary>
    /// A share or a change, from a fraction: 0.176 is "17.6%". The minus sign of a fall is left to the sentence.
    /// What is not quite nothing is not printed as 0%, and what is not quite all is not printed as 100%.
    /// </summary>
    public static string Percent(double fraction)
    {
        var percent = Math.Abs(fraction) * 100;
        var text = percent > 0 && percent < 0.05 ? TwoDigits(percent)
            : percent >= 99.5 && percent < 100 ? (Math.Floor(percent * 10) / 10).ToString("0.0", Plain)
            : percent >= 20 ? percent.ToString("#,##0", Plain)
            : percent.ToString("0.#", Plain);
        return $"{text}%";
    }

    /// <summary>A small number with the first two of its digits that are not zeros before them: 0.00342 is "0.0034".</summary>
    private static string TwoDigits(double size)
    {
        if (size <= 0)
        {
            return "0";
        }

        var places = Math.Min(15, 1 - (int)Math.Floor(Math.Log10(size)));
        return Math.Round(size, places).ToString("0.###############", Plain);
    }

    public static string Times(double ratio) => $"{(ratio >= 10 ? ratio.ToString("#,##0", Plain) : ratio.ToString("0.#", Plain))} times";

    public static string Count(double count) => count.ToString("#,##0", Plain);

    /// <summary>How closely two columns move together, as a plain two-place number between -1 and 1.</summary>
    public static string Link(double r) => r.ToString("0.00", Plain).Replace("-", "−");

    /// <summary>A value as the slip of a figure shows it: every digit that the arithmetic gave, to four places.</summary>
    public static string Exact(double value) => value.ToString("#,##0.####", Plain).Replace("-", "−");
}
