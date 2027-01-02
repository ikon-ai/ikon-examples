/// <summary>What a column of a file holds.</summary>
public enum ColumnKind
{
    Text,
    Number,
    Date,
}

/// <summary>A column of a file. Dates are kept as text, year first, so that they sort and compare as they are.</summary>
public sealed record Column(string Name, ColumnKind Kind)
{
    /// <summary>Reads one cell, or gives null for an empty one.</summary>
    public object? Read(object? cell, bool commaDecimals, string? dateFormat)
    {
        if (Cells.IsEmpty(cell))
        {
            return null;
        }

        return Kind switch
        {
            ColumnKind.Number => Cells.Number(cell!, commaDecimals),
            ColumnKind.Date => Cells.Date(cell!, dateFormat) is { } date ? date.TimeOfDay == TimeSpan.Zero ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : null,
            _ => Cells.Text(cell!),
        };
    }
}

/// <summary>Watches the cells of one column, and says at the end what it holds and how it is written.</summary>
public sealed class ColumnGuess(string name)
{
    private readonly HashSet<string> _dateFormats = [.. Cells.DateFormats];
    private bool _any;
    private bool _points = true;
    private bool _commas = true;
    private bool _real = true;

    public void See(object? cell)
    {
        if (Cells.IsEmpty(cell))
        {
            return;
        }

        _any = true;
        _points = _points && Cells.Number(cell!, commaDecimals: false) != null;
        _commas = _commas && Cells.Number(cell!, commaDecimals: true) != null;

        if (cell is DateTime)
        {
            return;
        }

        _real = false;
        _dateFormats.RemoveWhere(format => Cells.Date(cell!, format) == null);
    }

    public (Column Column, bool CommaDecimals, string? DateFormat) Decide()
    {
        if (_any && (_points || _commas))
        {
            return (new Column(name, ColumnKind.Number), !_points, null);
        }

        // Of the formats that fit every cell, the first one listed wins
        var format = Cells.DateFormats.FirstOrDefault(_dateFormats.Contains);
        return _any && (_real || format != null) ? (new Column(name, ColumnKind.Date), false, format) : (new Column(name, ColumnKind.Text), false, null);
    }
}

/// <summary>Reads what people write in cells.</summary>
public static partial class Cells
{
    public static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ssZ", "yyyy-MM-ddTHH:mm:ss.fffZ", "yyyy/M/d",
        "d.M.yyyy", "d.M.yyyy H:mm", "d.M.yyyy H.mm", "d/M/yyyy", "d/M/yyyy H:mm", "M/d/yyyy", "M/d/yyyy H:mm", "d MMM yyyy", "MMM d, yyyy",
    ];

    private static readonly HashSet<string> Nothing = new(StringComparer.OrdinalIgnoreCase) { "", "-", "–", "n/a", "na", "#n/a", "null", "none", "nan" };

    [GeneratedRegex(@"^[+-]?\d{1,3}([ \u00a0\u202f']\d{3})+(?=\D|$)|^[+-]?\d+")]
    private static partial Regex Whole { get; }

    public static bool IsEmpty(object? cell) => cell is null or DBNull || (cell is string text && Nothing.Contains(text.Trim()));

    public static string Text(object cell) => cell is DateTime date ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : Convert.ToString(cell, CultureInfo.InvariantCulture)!.Trim();

    /// <summary>A number with the marks people put around it: spaces between thousands, a currency or a percent sign.</summary>
    public static double? Number(object cell, bool commaDecimals)
    {
        switch (cell)
        {
            case double or int or long or decimal or float:
                return Convert.ToDouble(cell, CultureInfo.InvariantCulture);
            case not string:
                return null;
        }

        var text = ((string)cell).Trim().Trim('€', '$', '£', '¥', '%').Trim();

        // 007 and 0401234567 are codes or phone numbers, not amounts
        if (text.Length > 1 && text[0] == '0' && char.IsDigit(text[1]))
        {
            return null;
        }

        if (Whole.Match(text) is { Success: true } whole)
        {
            text = whole.Value.Replace(" ", "").Replace("\u00a0", "").Replace("\u202f", "").Replace("'", "") + text[whole.Length..];
        }

        var format = commaDecimals ? new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = "." } : NumberFormatInfo.InvariantInfo;
        var group = format.NumberGroupSeparator[0];
        var parts = text.Split(format.NumberDecimalSeparator)[0].Split(group);

        // The comma in "1,5" can't separate thousands, because three digits don't follow it
        if (text.LastIndexOf(group) > text.IndexOf(format.NumberDecimalSeparator[0]) && text.Contains(format.NumberDecimalSeparator[0]) || parts.Length > 1 && parts.Skip(1).Any(part => part.Length != 3))
        {
            return null;
        }

        return double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, format, out var number) && double.IsFinite(number) ? number : null;
    }

    public static DateTime? Date(object cell, string? format)
    {
        if (cell is DateTime real)
        {
            return real;
        }

        return format != null && cell is string text && DateTime.TryParseExact(text.Trim(), format, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date) ? date : null;
    }
}
