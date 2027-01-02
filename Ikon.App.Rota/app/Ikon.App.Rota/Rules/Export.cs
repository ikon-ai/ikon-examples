/// <summary>The plan as a file for a spreadsheet: one row for each person, one column for each day. The same on every machine.</summary>
public static class Export
{
    public static string Csv(Model model, sbyte[][] rows)
    {
        var team = model.Team;
        var csv = new StringBuilder();
        csv.Append("Name");

        for (var d = 0; d < model.Days; d++)
        {
            csv.Append(',').Append(team.Date(d).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        csv.Append(",Shifts,Paid hours,Nights,Weekend shifts\r\n");

        for (var p = 0; p < model.People; p++)
        {
            csv.Append(Cell(team.People[p].Name));

            for (var d = 0; d < model.Days; d++)
            {
                csv.Append(',').Append(rows[p][d] < 0 ? "" : Words.Of((Shift)rows[p][d]));
            }

            var (nights, weekends, shifts, hours) = model.Tally(rows[p]);
            csv.Append(CultureInfo.InvariantCulture, $",{shifts},{hours:0.##},{nights},{weekends}\r\n");
        }

        return csv.ToString();
    }

    /// <summary>A cell of text. One that a spreadsheet would run as a formula gets an apostrophe in front.</summary>
    public static string Cell(string text)
    {
        var safe = text.Length > 0 && "=+-@\t\r".Contains(text[0], StringComparison.Ordinal) ? "'" + text : text;
        return safe.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : safe;
    }
}
