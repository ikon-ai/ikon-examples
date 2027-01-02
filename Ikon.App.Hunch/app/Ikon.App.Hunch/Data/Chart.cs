public enum ChartKind
{
    Number,
    Bars,
    Columns,
    Line,
    Dots,
    Map,
    Table,
}

/// <summary>A question that is always on the board, and how its answer is drawn.</summary>
/// <param name="Unit">Written with the numbers: a currency sign, %, or a word such as km. Empty for none.</param>
/// <param name="Pick">For bars and columns, the SQL expression over one row that gives a bar's label, so that a press can pick its rows.</param>
public sealed record Chart(string Id, string Title, ChartKind Kind, string Sql, string Unit = "", string? Pick = null);

/// <summary>One line, or the bars, of a drawing.</summary>
public sealed record Series(string Name, IReadOnlyList<double?> Values, IReadOnlyList<string> Texts);

/// <summary>An answer ready to draw. Which of the fields are used depends on the kind.</summary>
public sealed record Drawing(ChartKind Kind, IReadOnlyList<string> Labels, IReadOnlyList<Series> Series, IReadOnlyList<double[]> Dots, IReadOnlyList<string[]> Cells, IReadOnlyList<string> Heads, string? Picked, string? Problem = null)
{
    public bool IsEmpty => Problem == null && Labels.Count == 0 && Dots.Count == 0 && Cells.Count == 0;

    public static Drawing Failed(ChartKind kind, string problem) => new(kind, [], [], [], [], [], null, problem);
}

/// <summary>Turns charts into drawings.</summary>
public static class Charts
{
    public const int MostCharts = 14;
    private const int MostLines = 5;

    /// <summary>
    /// Asks a chart's question. What was picked on a chart doesn't leave the rest of its own bars out: they stay, and the
    /// picked one stands out.
    /// </summary>
    /// <exception cref="HunchException">The question fails, or its answer doesn't fit the kind of chart.</exception>
    public static Drawing Draw(Book book, Chart chart, IReadOnlyList<Pick> picks)
    {
        var own = chart.Pick == null ? null : picks.FirstOrDefault(p => p.By == chart.Pick);
        var answer = book.Ask(chart.Sql, picks.Where(p => p != own), Most(chart.Kind) + 1);
        var rows = answer.Rows.Take(Most(chart.Kind)).ToList();
        var width = answer.Columns.Count;

        switch (chart.Kind)
        {
            case ChartKind.Number:
                Need(answer.Rows.Count <= 1, "a number has one row");
                return rows.Count == 0 || rows[0][0] is null ? Empty() : new(chart.Kind, [rows[0][0] is double value ? Texts.Number(value, chart.Unit) : (string)rows[0][0]!], [], [], [], [], null);

            case ChartKind.Table:
                return new(chart.Kind, [], [], [], [.. rows.Select(r => r.Select(c => c is double number ? Texts.Plain(number) : (string?)c ?? "").ToArray())], answer.Columns, null);

            case ChartKind.Dots or ChartKind.Map:
                Need(width is 2 or 3, chart.Kind == ChartKind.Map ? "a map's columns are longitude, latitude and, if you like, a size" : "the columns of dots are x, y and, if you like, a size");
                NeedNumbers(rows, 0);
                return new(chart.Kind, [], [], [.. rows.Where(r => r.All(c => c is double)).Select(r => r.Select(c => Math.Round((double)c!, 3)).ToArray())], [], answer.Columns, null);

            case ChartKind.Line when width == 3 && rows.Any(r => r[1] is string):
                NeedNumbers(rows, 2);
                return Pivot(rows);

            default:
                Need(width >= 2 && (chart.Kind == ChartKind.Line || width == 2), chart.Kind == ChartKind.Line ? "a line's columns are its label and then a number for each line" : "the columns are a label and one number");
                NeedNumbers(rows, 1);
                Need(chart.Kind != ChartKind.Line || width <= MostLines + 1, $"a line chart has at most {MostLines} lines");
                return new(chart.Kind, [.. rows.Select(r => Label(r[0]))], [.. Enumerable.Range(1, width - 1).Select(c => Line(answer.Columns[c], rows.Select(r => r[c] as double?)))], [], [], [], own?.Value);
        }

        Drawing Empty() => new(chart.Kind, [], [], [], [], [], null);

        Series Line(string name, IEnumerable<double?> values)
        {
            var list = values.ToList();
            return new Series(name, list, [.. list.Select(v => v is { } number ? Texts.Number(number, chart.Unit) : "")]);
        }

        // Rows of label, line and number become one line for each name, with the largest lines first
        Drawing Pivot(List<object?[]> long3)
        {
            var labels = long3.Select(r => Label(r[0])).Distinct().ToList();
            var lines = long3.GroupBy(r => Label(r[1])).OrderByDescending(g => g.Sum(r => r[2] as double? ?? 0)).Take(MostLines);
            return new(chart.Kind, labels, [.. lines.Select(g =>
            {
                var at = g.GroupBy(r => Label(r[0])).ToDictionary(r => r.Key, r => r.First()[2] as double?);
                return Line(g.Key, labels.Select(l => at.GetValueOrDefault(l)));
            })], [], [], [], null);
        }
    }

    /// <summary>Whether a press on this chart picks what its bars show: the expression has to give a bar's label for its rows.</summary>
    /// <exception cref="HunchException">The expression doesn't give the label of one of the bars.</exception>
    public static void CheckPick(Book book, Chart chart, Drawing drawing)
    {
        if (chart.Pick == null)
        {
            return;
        }

        Need(chart.Kind is ChartKind.Bars or ChartKind.Columns, "only bars and columns can be picked");
        var found = book.Ask($"SELECT DISTINCT CAST(({chart.Pick}\n) AS TEXT) FROM data", [], 5000).Rows.Select(r => Label(r[0])).ToHashSet();

        if (drawing.Labels.FirstOrDefault(label => !found.Contains(label)) is { } missing)
        {
            throw new HunchException($"The pick doesn't give the label {Book.Quote(missing)} for any row. It has to be the expression the label comes from.");
        }
    }

    private static string Label(object? cell) => cell switch
    {
        double number => number.ToString("0.##########", CultureInfo.InvariantCulture),
        string text => text,
        _ => "",
    };

    private static int Most(ChartKind kind) => kind switch
    {
        ChartKind.Number => 1,
        ChartKind.Bars => 12,
        ChartKind.Columns => 60,
        ChartKind.Dots or ChartKind.Map => 4000,
        ChartKind.Table => 50,
        _ => 1500,
    };

    private static void Need(bool fits, string what)
    {
        if (!fits)
        {
            throw new HunchException($"The answer doesn't fit the chart: {what}.");
        }
    }

    private static void NeedNumbers(List<object?[]> rows, int from) =>
        Need(rows.All(r => r.Skip(from).All(c => c is not string)), "the columns after the label have to be numbers");
}

/// <summary>Writes numbers the way they are read at a glance.</summary>
public static class Texts
{
    private const string Currencies = "£$€¥";

    public static string Number(double value, string unit)
    {
        var size = Math.Abs(value);
        var (shown, suffix) = size >= 999_500_000 ? (value / 1e9, "B") : size >= 999_500 ? (value / 1e6, "M") : size >= 10_000 ? (value / 1e3, "k") : (value, "");
        var number = (suffix.Length == 0 ? Plain(shown) : shown.ToString(Math.Abs(shown) >= 99.95 ? "0" : "0.#", CultureInfo.InvariantCulture)) + suffix;
        return unit.Length == 0 ? number : Currencies.Contains(unit) ? $"{(value < 0 ? "-" : "")}{unit}{number.TrimStart('-')}" : unit == "%" ? $"{number}%" : $"{number} {unit}";
    }

    /// <summary>The whole number, with as many decimals as say something.</summary>
    public static string Plain(double value) =>
        value.ToString(Math.Abs(value) >= 100 || value == Math.Floor(value) ? "#,0" : Math.Abs(value) >= 1 ? "0.#" : "0.###", CultureInfo.InvariantCulture);
}
