/// <summary>A file that Front Page can't make a story of. The message says why, to the person.</summary>
public sealed class PressException(string message) : Exception(message);

/// <summary>What a column of a file holds.</summary>
public enum Kind
{
    Text,
    Number,
    Date,
}

/// <summary>How long a stretch of time one label stands for.</summary>
public enum Grain
{
    Day,
    Month,
    Quarter,
    Year,

    /// <summary>A month without a year, such as "March".</summary>
    MonthOfYear,

    /// <summary>A quarter without a year, such as "Q2".</summary>
    QuarterOfYear,

    /// <summary>Seven days from a date. A column has it when its dates are seven days apart.</summary>
    Week,
}

/// <param name="Grain">For a date column, the finest stretch that its cells name.</param>
/// <param name="Unit">A sign that every number in the column carries, such as € or %, or nothing.</param>
public sealed record Column(string Name, Kind Kind, Grain Grain = Grain.Day, string Unit = "");

/// <summary>What was left out or changed while a file was read. The story's last part says each of these to the reader.</summary>
/// <param name="CutCells">Cells whose text was longer than a cell may be, and was cut.</param>
/// <param name="OtherSheets">Sheets of a workbook after the first one. They are not read.</param>
/// <param name="LinesAbove">Lines above the row that names the columns.</param>
/// <param name="TotalRows">Rows that are called a total. They are left out so that nothing is counted twice.</param>
/// <param name="Said">Whole sentences about cells that could be read in more than one way, and which way they were read.</param>
public sealed record ReadNotes(int CutCells, int OtherSheets, int LinesAbove, int TotalRows, IReadOnlyList<string>? Said = null);

/// <summary>How much of a file is taken into memory.</summary>
/// <param name="Unpacked">The most bytes that the parts of an Excel file may say they unpack to.</param>
/// <param name="Cell">The most characters of one cell. A longer text is cut, and the story says how many were.</param>
/// <param name="Text">The most characters of all cells together, counted after the cut. An Excel file keeps a repeated text once, so a small file can hold far more text than its size.</param>
/// <param name="Cells">The most cells, empty ones included.</param>
public sealed record SheetLimits(long Unpacked = 100L * 1024 * 1024, int Cell = 200, long Text = 8_000_000, int Cells = 400_000, int Rows = 20_000, int Columns = 40);

/// <summary>A file's first sheet in memory. A cell is null, a double, a DateTime or a string.</summary>
public sealed class Sheet
{
    private static readonly HashSet<string> Totals = new(StringComparer.OrdinalIgnoreCase) { "total", "totals", "grand total", "sum", "subtotal", "all", "yhteensä", "summa", "gesamt", "totalt" };

    public required IReadOnlyList<Column> Columns { get; init; }
    public required IReadOnlyList<object?[]> Rows { get; init; }
    public required ReadNotes Notes { get; init; }

    /// <summary>For each row, its number in the file as a spreadsheet program counts it: the first line of the file is row 1.</summary>
    public IReadOnlyList<int> Lines { get; init; } = [];

    static Sheet() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>Reads a CSV or Excel file. The first row that looks like the names of the columns names them.</summary>
    public static Sheet Open(Stream file, string name, SheetLimits? limits = null)
    {
        limits ??= new SheetLimits();

        try
        {
            var excel = Path.GetExtension(name).ToLowerInvariant() is ".xlsx" or ".xls";

            if (excel)
            {
                CheckUnpacked(file, limits.Unpacked);
            }

            var (raw, lines, cut, others) = Read(file, excel, limits);
            var (head, isGuessed) = HeadRow(raw);

            if (head < 0 || raw.Count - head - 1 <= 0)
            {
                throw new PressException("The file has no rows under its column names.");
            }

            var names = Names(raw[head]);
            var guesses = names.Select(_ => new ColumnGuess()).ToList();
            var totals = 0;
            var kept = new List<object?[]>();
            var keptLines = new List<int>();
            var said = new List<string>();

            if (isGuessed)
            {
                said.Add("No row of the file looks like the names of its columns, so the first full row was taken for them, although it holds numbers. That row is in no figure.");
            }

            foreach (var (row, at) in raw.Select((row, at) => (row, at)).Skip(head + 1))
            {
                if (row.FirstOrDefault(cell => !Cells.IsEmpty(cell)) is string first && Totals.Contains(first.Trim().TrimEnd(':')))
                {
                    totals++;
                    continue;
                }

                kept.Add(row);
                keptLines.Add(lines[at]);

                for (var i = 0; i < Math.Min(row.Length, guesses.Count); i++)
                {
                    guesses[i].See(row[i]);
                }
            }

            if (kept.Count == 0)
            {
                throw new PressException("The file has no rows under its column names.");
            }

            if (kept.Count > limits.Rows)
            {
                throw new PressException(TooBig(limits));
            }

            var decided = guesses.Select((g, i) => g.Decide(names[i])).ToList();
            var rows = kept.Select(row => decided.Select((d, i) => i < row.Length ? d.Read(row[i]) : null).ToArray()).ToList();
            var columns = decided.Select(d => d.Column).ToList();
            said.AddRange(decided.Select(d => d.Said).OfType<string>());

            for (var i = 0; i < columns.Count; i++)
            {
                // A workbook keeps "Jan 25" as the first day of January, and a weekly file names each week by one of its days
                if (columns[i] is { Kind: Kind.Date, Grain: Grain.Day } && Times.StretchOf([.. rows.Select(row => row[i]).OfType<DateTime>()]) is { } stretch)
                {
                    columns[i] = columns[i] with { Grain = stretch.Grain };
                    said.Add($"The dates in {columns[i].Name} are {stretch.Why}, so each one is read as a {Times.Word(stretch.Grain)}.");
                }
            }

            return new Sheet { Columns = columns, Rows = rows, Notes = new ReadNotes(cut, others, head, totals, said), Lines = keptLines };
        }
        catch (Exception e) when (e is ExcelReaderException or InvalidDataException or DecoderFallbackException)
        {
            throw new PressException("The file can't be read. Save it as CSV or Excel and try again.");
        }
    }

    /// <summary>
    /// Whether the file is a workbook that Excel has encrypted. Such a file is not a zip but holds one, which the reader would unpack
    /// with Excel's built-in password without anything having checked its size.
    /// </summary>
    public static bool IsEncrypted(Stream file)
    {
        var bytes = new MemoryStream();
        file.Position = 0;
        file.CopyTo(bytes);
        file.Position = 0;

        // An encrypted workbook is an OLE file with a part of this name, which is written in UTF-16
        return bytes.GetBuffer().AsSpan(0, (int)bytes.Length).IndexOf(Encoding.Unicode.GetBytes("EncryptedPackage")) >= 0;
    }

    /// <summary>Refuses a zip whose parts say that they unpack to too much, and an encrypted workbook. An old .xls is not a zip and is as large as it looks.</summary>
    private static void CheckUnpacked(Stream file, long largest)
    {
        var isZip = file.ReadByte() == 'P' && file.ReadByte() == 'K';
        file.Position = 0;

        if (!isZip)
        {
            if (IsEncrypted(file))
            {
                throw new PressException("The file is protected with a password. Save it without one and try again.");
            }

            return;
        }

        using (var zip = new System.IO.Compression.ZipArchive(file, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true))
        {
            if (zip.Entries.Sum(e => e.Length) > largest)
            {
                throw new PressException("The file is too large once it is unpacked. Save a smaller part of it and try again.");
            }
        }

        file.Position = 0;
    }

    private static (List<object?[]> Rows, List<int> Lines, int Cut, int OtherSheets) Read(Stream file, bool excel, SheetLimits limits)
    {
        using var reader = excel
            ? ExcelReaderFactory.CreateReader(file, new ExcelReaderConfiguration { LeaveOpen = true })
            : ExcelReaderFactory.CreateCsvReader(file, new ExcelReaderConfiguration { LeaveOpen = true, FallbackEncoding = Encoding.GetEncoding(1252), AutodetectSeparators = [',', ';', '\t', '|'] });

        var rows = new List<object?[]>();
        var lines = new List<int>();
        var cut = 0;
        var text = 0L;
        var cells = 0L;

        while (reader.Read())
        {
            if (reader.FieldCount > limits.Columns && Enumerable.Range(limits.Columns, reader.FieldCount - limits.Columns).Any(i => !Cells.IsEmpty(reader.GetValue(i))))
            {
                throw new PressException($"The file has more than {limits.Columns} columns. Save the ones that matter and try again.");
            }

            var row = new object?[Math.Min(reader.FieldCount, limits.Columns)];

            for (var i = 0; i < row.Length; i++)
            {
                var value = reader.GetValue(i);

                // A workbook keeps 15% as 0.15 and a price as a bare number: the sign is in the cell's format. With the sign written out, the cell is read as the same cell of a CSV file is
                if (excel && value is double real && double.IsFinite(real) && Cells.FormatUnit(reader.GetNumberFormatString(i)) is { Length: > 0 } unit)
                {
                    value = Cells.Signed(real, unit);
                }

                if (value is string words && words.Length > limits.Cell)
                {
                    value = words[..limits.Cell];
                    cut++;
                }

                text += value is string kept ? kept.Length : 0;
                row[i] = value;
            }

            if (row.All(Cells.IsEmpty))
            {
                continue;
            }

            rows.Add(row);
            lines.Add(reader.Depth + 1);
            cells += row.Length;

            if (text > limits.Text)
            {
                throw new PressException("The file has too much text in it. Save a smaller part of it and try again.");
            }

            // A few lines more than the rows a story may have: the column names and a title above them are lines too. The rows themselves are counted once those are known
            if (rows.Count > limits.Rows + 20 || cells > limits.Cells)
            {
                throw new PressException(TooBig(limits));
            }
        }

        return (rows, lines, cut, excel ? Math.Max(0, reader.ResultsCount - 1) : 0);
    }

    private static string TooBig(SheetLimits limits) => $"The file is too big: a story is made of at most {limits.Rows.ToString("N0", CultureInfo.InvariantCulture)} rows and {limits.Cells.ToString("N0", CultureInfo.InvariantCulture)} cells.";

    /// <summary>
    /// The row that names the columns: the first of the top rows that has at least six tenths as many cells filled as the widest of them, holds a word and holds no number.
    /// A title or a date above the table is narrower, so it is passed over. A year is a name when the cells under it are not years too, as in "Region, 2023, 2024".
    /// </summary>
    /// <returns>The row, and whether it was taken although it holds numbers, because no row looked like names.</returns>
    private static (int Row, bool IsGuessed) HeadRow(List<object?[]> rows)
    {
        var top = rows.Take(12).ToList();

        if (top.Count == 0)
        {
            return (-1, false);
        }

        var wide = Math.Max(1, (int)Math.Ceiling(top.Max(Filled) * 0.6));

        for (var i = 0; i < top.Count; i++)
        {
            var row = top[i];

            if (Filled(row) >= wide && row.Any(IsWord) && Enumerable.Range(0, row.Length).All(c => Cells.IsEmpty(row[c]) || IsWord(row[c]) || IsYear(row[c]) && top.Skip(i + 1).Any(under => c < under.Length && !Cells.IsEmpty(under[c]) && !IsYear(under[c]))))
            {
                return (i, false);
            }
        }

        return (top.FindIndex(row => Filled(row) >= wide), true);

        static int Filled(object?[] row) => row.Count(cell => !Cells.IsEmpty(cell));

        static bool IsWord(object? cell) => cell is string text && !Cells.IsEmpty(cell) && Cells.Number(text, false) == null;

        static bool IsYear(object? cell) => cell != null && Cells.Number(cell, false) is { } year && year == Math.Floor(year) && year is >= 1900 and <= 2100;
    }

    private static List<string> Names(object?[] row)
    {
        var names = new List<string>();

        foreach (var (cell, i) in row.Select((cell, i) => (cell, i)))
        {
            var name = Cells.IsEmpty(cell) ? $"Column {i + 1}" : Regex.Replace(Cells.Text(cell!), @"[\s""\[\]`{}«»]+", " ").Trim();
            var unique = name;

            for (var n = 2; names.Contains(unique, StringComparer.OrdinalIgnoreCase); n++)
            {
                unique = $"{name} {n}";
            }

            names.Add(unique);
        }

        return names;
    }
}

/// <summary>Watches the cells of one column, and says at the end what it holds and how it is written.</summary>
public sealed class ColumnGuess
{
    private const int MostDatesKept = 2000;

    private readonly HashSet<string> _dateFormats = [.. Cells.DateFormats];
    private readonly HashSet<string> _units = [];

    // Dates written with slashes, kept while they can still be read with the day first and with the month first
    private readonly HashSet<string> _slashed = [];
    private bool _any;
    private bool _points = true;
    private bool _commas = true;
    private bool _realDates = true;
    private bool _named = true;
    private bool _namedWithYear = true;
    private bool _wholeYears = true;

    // The first cell with one mark and three digits after it, such as "1.234": a whole number to some and a decimal to others
    private string? _twoWays;

    // Such a cell that starts with 0, as only a decimal does
    private bool _startsWithZero;

    // A cell of four or more digits without a mark: this column puts no mark between thousands, so a mark in it is a decimal mark
    private bool _longUnmarked;

    public void See(object? cell)
    {
        if (Cells.IsEmpty(cell))
        {
            return;
        }

        _any = true;
        _points = _points && Cells.Number(cell!, commaDecimals: false) != null;
        _commas = _commas && Cells.Number(cell!, commaDecimals: true) != null;
        _wholeYears = _wholeYears && Cells.Number(cell!, false) is { } year && year == Math.Floor(year) && year is >= 1900 and <= 2100;
        _units.Add(Cells.Unit(cell!));

        if (cell is DateTime)
        {
            _named = _namedWithYear = false;
            return;
        }

        if (cell is string written && Cells.Bare(written) is { } bare)
        {
            if (Cells.OneMark.IsMatch(bare.Digits))
            {
                _twoWays ??= bare.Digits;
                _startsWithZero = _startsWithZero || bare.Digits[0] == '0';
            }

            _longUnmarked = _longUnmarked || bare.Digits.Length >= 4 && bare.Digits.All(char.IsAsciiDigit);
        }

        _realDates = false;
        _dateFormats.RemoveWhere(format => Cells.Date(cell!, format) == null);

        if (cell is string slashed && slashed.Contains('/') && _slashed.Count < MostDatesKept)
        {
            _slashed.Add(slashed.Trim());
        }

        var named = cell is string text ? Cells.Named(text) : null;
        _named = _named && named is { HasYear: false };
        _namedWithYear = _namedWithYear && named is { HasYear: true };
    }

    public Decided Decide(string name)
    {
        if (!_any)
        {
            return new Decided(new Column(name, Kind.Text), false, null);
        }

        // A column of years is time, not an amount to add up
        if (_wholeYears && Regex.IsMatch(Cells.Spaced(name), @"\b(year|vuosi|jahr|år)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            return new Decided(new Column(name, Kind.Date, Grain.Year), false, "year");
        }

        if (_points || _commas)
        {
            var commaDecimals = !_points;
            string? said = null;

            // "1.234" and "12.500" fit both readings. Nothing in the file settles it for certain, so the story says which reading was taken
            if (_points && _commas && _twoWays is { } sample)
            {
                var isDecimal = _startsWithZero || _longUnmarked;
                commaDecimals = sample.Contains(',') == isDecimal;
                said = $"Numbers such as {sample} in {name} can be read two ways. They were read as {(isDecimal ? "decimals" : "whole numbers")}, so {sample} is {Cells.Number(sample, commaDecimals)!.Value.ToString("0.####", CultureInfo.InvariantCulture)}.";
            }

            return new Decided(new Column(name, Kind.Number, Unit: _units.Count == 1 ? _units.First() : ""), commaDecimals, null, said);
        }

        if (_named || _namedWithYear)
        {
            return new Decided(new Column(name, Kind.Date), false, "named");
        }

        // Of the formats that fit every cell, the first one listed wins
        var fits = Cells.DateFormats.Where(_dateFormats.Contains).ToList();

        if (fits.Count == 0)
        {
            return _realDates ? new Decided(new Column(name, Kind.Date), false, null) : new Decided(new Column(name, Kind.Text), false, null);
        }

        var format = fits[0];
        var monthFirst = format.Replace("d/M/", "M/d/");

        if (!format.StartsWith("d/M/", StringComparison.Ordinal) || !fits.Contains(monthFirst))
        {
            return new Decided(new Column(name, Kind.Date), false, format);
        }

        // 3/4/2025 is 3 April to some and 4 March to others. The reading whose dates come at even steps is taken, the day first when that does not settle it, and the story says which
        var other = monthFirst;

        if (Times.IsRegular(Dates(monthFirst)) && !Times.IsRegular(Dates(format)))
        {
            (format, other) = (monthFirst, format);
        }

        var differs = _slashed.FirstOrDefault(text => Cells.Date(text, format) != Cells.Date(text, other));
        var saidOfDates = differs == null ? null
            : $"Dates such as {differs} in {name} can be read with the day first or with the month first. They were read with the {(format[0] == 'd' ? "day" : "month")} first, so {differs} is {Times.Label(Cells.Date(differs, format)!.Value, Grain.Day)}.";
        return new Decided(new Column(name, Kind.Date), false, format, saidOfDates);

        List<DateTime> Dates(string read) => [.. _slashed.Select(text => Cells.Date(text, read)).OfType<DateTime>()];
    }
}

/// <summary>A column and how its cells are read.</summary>
/// <param name="DateFormat">A format, "year" for a number that is a year, "named" for months and quarters in words, or null.</param>
/// <param name="Said">A sentence for the reader when the cells could be read in more than one way, or null.</param>
public sealed record Decided(Column Column, bool CommaDecimals, string? DateFormat, string? Said = null)
{
    private Grain _grain = Grain.Year;

    /// <summary>The column with the finest stretch of time seen in the cells that were read so far.</summary>
    public Column Column { get; private set; } = Column;

    /// <summary>Reads one cell, or gives null for an empty one.</summary>
    public object? Read(object? cell)
    {
        if (Cells.IsEmpty(cell))
        {
            return null;
        }

        switch (Column.Kind)
        {
            case Kind.Number:
                return Cells.Number(cell!, CommaDecimals);
            case Kind.Text:
                return Cells.Clean(Cells.Text(cell!)) is { Length: > 0 } text ? text : null;
        }

        var (date, grain) = DateFormat switch
        {
            "year" => (new DateTime((int)Cells.Number(cell!, false)!.Value, 1, 1), Grain.Year),
            "named" => Cells.Named((string)cell!) is { } named ? (named.Start, named.Grain) : (default(DateTime?), Grain.Day),
            "yyyy-MM" or "MMM yyyy" or "MMMM yyyy" or "MMM-yy" or "MMM yy" => (Cells.Date(cell!, DateFormat), Grain.Month),
            _ => (Cells.Date(cell!, DateFormat)?.Date, Grain.Day),
        };

        if (date == null)
        {
            return null;
        }

        if (Finer(grain, _grain))
        {
            _grain = grain;
            Column = Column with { Grain = grain };
        }

        return date;
    }

    private static bool Finer(Grain a, Grain b) => Order(a) < Order(b);

    private static int Order(Grain grain) => grain switch
    {
        Grain.Day or Grain.Week => 0,
        Grain.Month or Grain.MonthOfYear => 1,
        Grain.Quarter or Grain.QuarterOfYear => 2,
        _ => 3,
    };
}

/// <summary>A month or a quarter that a cell names in words.</summary>
public sealed record NamedTime(DateTime Start, Grain Grain, bool HasYear);

/// <summary>Reads what people write in cells.</summary>
public static partial class Cells
{
    public static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ssZ", "yyyy-MM-ddTHH:mm:ss.fffZ", "yyyy/M/d",
        "d.M.yyyy", "d.M.yyyy H:mm", "d.M.yyyy H.mm", "d/M/yyyy", "d/M/yyyy H:mm", "M/d/yyyy", "M/d/yyyy H:mm", "d MMM yyyy", "MMM d, yyyy",
        "yyyy-MM", "MMM yyyy", "MMMM yyyy", "MMM-yy", "MMM yy",
    ];

    private static readonly string[] Months = ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"];
    private static readonly HashSet<string> Nothing = new(StringComparer.OrdinalIgnoreCase) { "", "-", "–", "n/a", "na", "#n/a", "null", "none", "nan" };
    private static readonly char[] Signs = ['€', '$', '£', '¥', '%'];

    /// <summary>One mark with one to three digits before it and exactly three after it: "1.234", "12,500".</summary>
    [GeneratedRegex(@"^\d{1,3}[.,]\d{3}$")]
    public static partial Regex OneMark { get; }

    [GeneratedRegex(@"^[+-]?\d{1,3}([ \u00a0\u202f']\d{3})+(?=\D|$)|^[+-]?\d+")]
    private static partial Regex Whole { get; }

    [GeneratedRegex(@"^(?:Q([1-4])(?:[ /-]?((?:19|20)\d\d))?|((?:19|20)\d\d)[ /-]?Q([1-4]))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuarterName { get; }

    // What a workbook writes into a format to say which money and which language it is in: [$€-40B], or [$-409] for a language alone. The dollar sign that opens it is no money
    [GeneratedRegex(@"\[\$([^\-\]]*)(-[0-9A-Fa-f]+)?\]")]
    private static partial Regex LocaleOfFormat { get; }

    [GeneratedRegex(@"[\p{Cc}\p{Cf}{}«»\s]+")]
    private static partial Regex NotInALabel { get; }

    public static bool IsEmpty(object? cell) => cell is null or DBNull || (cell is string text && Nothing.Contains(text.Trim()));

    public static string Text(object cell) => cell is DateTime date ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : Convert.ToString(cell, CultureInfo.InvariantCulture)!.Trim();

    /// <summary>
    /// A cell's text as a story may print it. Braces would be taken for a figure's key, « and » close the marks that a model is given the file's words between,
    /// and a line break or another character that cannot be seen has no place in a sentence.
    /// </summary>
    public static string Clean(string text) => NotInALabel.Replace(text, " ").Trim();

    /// <summary>A column's name as its words are looked at: "conversion_rate" is "conversion rate".</summary>
    public static string Spaced(string name) => name.Replace('_', ' ');

    /// <summary>The sign of money or of a percentage that a cell is written with, or nothing.</summary>
    public static string Unit(object cell) => cell is string text && text.Trim().TrimStart('-', '−', '+').Trim() is { Length: > 1 } trimmed
        ? Signs.Contains(trimmed[0]) ? trimmed[..1] : Signs.Contains(trimmed[^1]) ? trimmed[^1..] : ""
        : "";

    /// <summary>The sign that a workbook's number format puts on a cell: "%" for "0.0%", "€" for "#,##0.00 €". Nothing for a format without one.</summary>
    public static string FormatUnit(string? format)
    {
        if (string.IsNullOrEmpty(format))
        {
            return "";
        }

        var plain = LocaleOfFormat.Replace(format, found => found.Groups[1].Value);

        if (plain.Contains('%'))
        {
            return "%";
        }

        var at = plain.IndexOfAny(['€', '$', '£', '¥']);
        return at >= 0 ? plain[at].ToString() : "";
    }

    /// <summary>A workbook's number as a CSV file would have it, with its sign. A workbook keeps 15% as 0.15.</summary>
    public static string Signed(double value, string unit)
    {
        // Rounded, because 0.15 times 100 is not exactly 15 in a computer
        var shown = unit == "%" ? Math.Round(value * 100, 10) : value;
        var text = shown.ToString("0.###############", CultureInfo.InvariantCulture);
        return unit == "%" ? $"{text}%" : $"{unit}{text}";
    }

    /// <summary>A cell's number without what stands around it: the sign of money or percent, and a minus before or after that sign. Null for two minus signs.</summary>
    public static (string Digits, bool IsMinus)? Bare(string cell)
    {
        var text = cell;
        var isSigned = false;
        var isMinus = false;

        // Twice, because the minus can stand before the sign of money or after it: "-€500", "€-500"
        for (var n = 0; n < 2; n++)
        {
            text = text.Trim().Trim(Signs).Trim();

            if (text.Length > 0 && text[0] is '-' or '−' or '+')
            {
                if (isSigned)
                {
                    return null;
                }

                isSigned = true;
                isMinus = text[0] != '+';
                text = text[1..];
            }
        }

        return (text.Trim(), isMinus);
    }

    /// <summary>A number with the marks people put around it: spaces between thousands, a currency or a percent sign.</summary>
    public static double? Number(object cell, bool commaDecimals)
    {
        switch (cell)
        {
            case double or int or long or decimal or float:
                var real = Convert.ToDouble(cell, CultureInfo.InvariantCulture);
                return double.IsFinite(real) ? real : null;
            case not string:
                return null;
        }

        if (Bare((string)cell) is not { } bare || bare.Digits.Length == 0)
        {
            return null;
        }

        var text = bare.Digits;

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

        return double.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, format, out var number) && double.IsFinite(number) ? bare.IsMinus ? -number : number : null;
    }

    public static DateTime? Date(object cell, string? format)
    {
        if (cell is DateTime real)
        {
            return real;
        }

        return format != null && cell is string text && DateTime.TryParseExact(text.Trim(), format, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date) ? date : null;
    }

    /// <summary>A month ("Mar", "March") or a quarter ("Q2", "Q2 2025", "2025 Q2") in words. One without a year is placed in the year 2000, which is never shown.</summary>
    public static NamedTime? Named(string text)
    {
        text = text.Trim().TrimEnd('.');

        if (QuarterName.Match(text) is { Success: true } quarter)
        {
            var q = int.Parse(quarter.Groups[1].Success ? quarter.Groups[1].Value : quarter.Groups[4].Value, CultureInfo.InvariantCulture);
            var year = quarter.Groups[2].Success ? quarter.Groups[2].Value : quarter.Groups[3].Value;
            return year.Length > 0 ? new NamedTime(new DateTime(int.Parse(year, CultureInfo.InvariantCulture), q * 3 - 2, 1), Grain.Quarter, true) : new NamedTime(new DateTime(2000, q * 3 - 2, 1), Grain.QuarterOfYear, false);
        }

        var month = Array.FindIndex(Months, m => m.Equals(text, StringComparison.OrdinalIgnoreCase) || text.Length == 3 && m.StartsWith(text, StringComparison.OrdinalIgnoreCase));
        return month >= 0 ? new NamedTime(new DateTime(2000, month + 1, 1), Grain.MonthOfYear, false) : null;
    }
}
