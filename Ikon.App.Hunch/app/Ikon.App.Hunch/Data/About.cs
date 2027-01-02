/// <summary>Writes a file down for the analyst: its columns, what they hold and a few rows.</summary>
public static class About
{
    private const int LongestCell = 80;

    public static string Describe(Book book, string name)
    {
        var text = new StringBuilder($"The file {name} has {book.Rows} rows. Its columns:\n");

        foreach (var column in book.Columns)
        {
            var quoted = $"\"{column.Name}\"";
            var sums = book.Ask($"SELECT count({quoted}), count(DISTINCT {quoted}), min({quoted}), max({quoted}) FROM everything", [], 1).Rows[0];
            text.Append(CultureInfo.InvariantCulture, $"- {quoted} {column.Kind.ToString().ToLowerInvariant()}, {sums[1]} different");

            if ((double)sums[0]! < book.Rows)
            {
                text.Append(CultureInfo.InvariantCulture, $", empty in {book.Rows - (double)sums[0]!} rows");
            }

            text.Append(column.Kind == ColumnKind.Text
                ? $", most often {string.Join("; ", book.Ask($"SELECT {quoted}, count(*) FROM everything WHERE {quoted} IS NOT NULL GROUP BY 1 ORDER BY 2 DESC", [], 6).Rows.Select(r => $"{Cell(r[0])} ({Cell(r[1])})"))}\n"
                : $", from {Cell(sums[2])} to {Cell(sums[3])}\n");
        }

        return text.Append("The first rows:\n").Append(Write(book.Ask("SELECT * FROM everything", [], 4), 4)).ToString();
    }

    public static string Write(Answer answer, int most)
    {
        var lines = answer.Rows.Take(most).Select(r => string.Join(" | ", r.Select(Cell)));
        return $"{string.Join(" | ", answer.Columns)}\n{string.Join("\n", lines)}{(answer.Rows.Count > most ? "\nThere are more rows." : "")}";
    }

    private static string Cell(object? cell) => cell switch
    {
        double number => number.ToString("0.####", CultureInfo.InvariantCulture),
        string text => text.Length > LongestCell ? $"{text[..LongestCell]}…" : text,
        _ => "",
    };
}
