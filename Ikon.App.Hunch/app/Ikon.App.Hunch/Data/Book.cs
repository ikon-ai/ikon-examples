/// <summary>A file or a question that Hunch can't work with. The message says why, to the person or to the AI.</summary>
public sealed class HunchException(string message) : Exception(message);

/// <summary>Only the rows where the expression has the value: what a press on a bar picks.</summary>
/// <param name="By">An SQL expression over one row, such as country or strftime('%Y', date).</param>
/// <param name="Label">What the person sees, such as Finland.</param>
public sealed record Pick(string By, string Value, string Label);

/// <summary>What a question gives back. A cell is null, a double or a string.</summary>
public sealed record Answer(IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows);

/// <summary>How much of a file is taken into memory.</summary>
/// <param name="Unpacked">The most bytes that the parts of an Excel file may say they unpack to.</param>
/// <param name="Cell">The most characters of one cell. A longer text is cut.</param>
/// <param name="Text">The most characters of all cells together, counted after the cut. An Excel file keeps a repeated text once, so a small file can hold far more text than its size.</param>
public sealed record BookLimits(long Unpacked = 200L * 1024 * 1024, int Cell = 2000, long Text = 40_000_000);

/// <summary>
/// One file in a database in memory. Questions are SQL that an AI writes from what is in the file, so the database refuses
/// everything but reading its two tables: data has the picked rows, and everything has them all.
/// </summary>
public sealed class Book : IDisposable
{
    public const int MostRows = 200_000;
    public const int MostColumns = 60;
    private const int LongestSql = 4000;

    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(4);

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly Lock _gate = new();
    private long _deadline = long.MaxValue;

    // SQLite calls these for as long as the connection is open, so these fields keep them from being garbage collected
    private readonly strdelegate_authorizer _onlyReading;
    private readonly delegate_progress _onlySoLong;

    public IReadOnlyList<Column> Columns { get; private set; } = [];
    public int Rows { get; private set; }

    static Book() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private Book()
    {
        _onlyReading = (_, action, name, function, _, _) => action switch
        {
            raw.SQLITE_SELECT or raw.SQLITE_READ or raw.SQLITE_RECURSIVE => raw.SQLITE_OK,
            raw.SQLITE_FUNCTION when !"load_extension".Equals(function, StringComparison.OrdinalIgnoreCase) => raw.SQLITE_OK,
            _ => raw.SQLITE_DENY,
        };
        _onlySoLong = _ => Environment.TickCount64 > _deadline ? 1 : 0;
    }

    /// <summary>Reads a CSV or Excel file. The first row that has anything in it names the columns.</summary>
    public static Book Open(Stream file, string name, BookLimits? limits = null)
    {
        limits ??= new BookLimits();
        var book = new Book();

        try
        {
            var excel = Path.GetExtension(name).ToLowerInvariant() is ".xlsx" or ".xls";
            var names = new List<string>();
            var guesses = new List<ColumnGuess>();

            if (excel)
            {
                CheckUnpacked(file, limits.Unpacked);
            }

            var text = 0L;

            foreach (var row in Read(file, excel, limits.Cell))
            {
                text += row.Sum(cell => cell is string words ? words.Length : 0L);

                if (text > limits.Text)
                {
                    throw new HunchException("The file has too much text in it. Save a smaller part of it and try again.");
                }

                if (names.Count == 0)
                {
                    names = Names(row);
                    guesses = [.. names.Select(n => new ColumnGuess(n))];
                    continue;
                }

                for (var i = 0; i < Math.Min(row.Length, guesses.Count); i++)
                {
                    guesses[i].See(row[i]);
                }

                if (++book.Rows > MostRows)
                {
                    throw new HunchException($"The file has more than {MostRows:N0} rows.");
                }
            }

            if (book.Rows == 0)
            {
                throw new HunchException("The file has no rows under its first one.");
            }

            var decided = guesses.Select(g => g.Decide()).ToList();
            book.Columns = [.. decided.Select(d => d.Column)];
            file.Position = 0;
            book.Fill(Read(file, excel, limits.Cell).Skip(1).Select(row => decided.Select((d, i) => i < row.Length ? d.Column.Read(row[i], d.CommaDecimals, d.DateFormat) : null)));
            return book;
        }
        catch (Exception e) when (e is ExcelReaderException or InvalidDataException or DecoderFallbackException)
        {
            book.Dispose();
            throw new HunchException("The file can't be read. Save it as CSV or Excel and try again.");
        }
        catch
        {
            book.Dispose();
            throw;
        }
    }

    /// <summary>Answers one SQL question about the picked rows.</summary>
    public Answer Ask(string sql, IEnumerable<Pick> picks, int most)
    {
        sql = sql.Trim().TrimEnd(';');

        if (sql.Length is 0 or > LongestSql)
        {
            throw new HunchException($"A question has 1 to {LongestSql} characters.");
        }

        // The line breaks end a comment in the question before it can swallow the rest
        var where = string.Join(" AND ", picks.Select(p => $"CAST(({p.By}\n) AS TEXT) = {Quote(p.Value)}"));
        var whole = $"WITH data AS (SELECT * FROM everything{(where.Length > 0 ? $" WHERE {where}" : "")}) SELECT * FROM ({sql}\n) LIMIT {most}";

        lock (_gate)
        {
            _deadline = Environment.TickCount64 + (long)Longest.TotalMilliseconds;

            try
            {
                using var command = _connection.CreateCommand();
                command.CommandText = whole;
                using var reader = command.ExecuteReader();
                var rows = new List<object?[]>();

                while (reader.Read())
                {
                    rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i) switch
                    {
                        long number => (double)number,
                        double number => number,
                        string text => text,
                        _ => (object?)null,
                    })]);
                }

                var answer = new Answer([.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)], rows);

                // A second statement after the question runs only here, where the database refuses anything but another question
                return reader.NextResult() ? throw new HunchException("Ask one question at a time.") : answer;
            }
            catch (SqliteException e)
            {
                throw new HunchException(e.SqliteErrorCode == raw.SQLITE_INTERRUPT ? "The question took too long. Ask for less." : e.Message);
            }
        }
    }

    public static string Quote(string text) => $"'{text.Replace("'", "''")}'";

    public void Dispose() => _connection.Dispose();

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
                throw new HunchException("The file is protected with a password. Save it without one and try again.");
            }

            return;
        }

        using (var zip = new System.IO.Compression.ZipArchive(file, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true))
        {
            if (zip.Entries.Sum(e => e.Length) > largest)
            {
                throw new HunchException("The file is too large once it is unpacked. Save a smaller part of it and try again.");
            }
        }

        file.Position = 0;
    }

    private static IEnumerable<object?[]> Read(Stream file, bool excel, int longestCell)
    {
        using var reader = excel
            ? ExcelReaderFactory.CreateReader(file, new ExcelReaderConfiguration { LeaveOpen = true })
            : ExcelReaderFactory.CreateCsvReader(file, new ExcelReaderConfiguration { LeaveOpen = true, FallbackEncoding = Encoding.GetEncoding(1252), AutodetectSeparators = [',', ';', '\t', '|'] });

        while (reader.Read())
        {
            var row = new object?[Math.Min(reader.FieldCount, MostColumns)];

            for (var i = 0; i < row.Length; i++)
            {
                row[i] = reader.GetValue(i) is string words && words.Length > longestCell ? words[..longestCell] : reader.GetValue(i);
            }

            if (!row.All(Cells.IsEmpty))
            {
                yield return row;
            }
        }
    }

    private static List<string> Names(object?[] row)
    {
        var names = new List<string>();

        foreach (var (cell, i) in row.Select((cell, i) => (cell, i)))
        {
            var name = Cells.IsEmpty(cell) ? $"column {i + 1}" : Regex.Replace(Cells.Text(cell!), @"[\s""\[\]`]+", " ").Trim();
            var unique = name;

            for (var n = 2; names.Contains(unique, StringComparer.OrdinalIgnoreCase); n++)
            {
                unique = $"{name} {n}";
            }

            names.Add(unique);
        }

        return names;
    }

    private void Fill(IEnumerable<IEnumerable<object?>> rows)
    {
        _connection.Open();
        _connection.CreateAggregate<double?, List<double>?, double?>("median", null, (seen, value) =>
        {
            seen ??= [];

            if (value is { } number)
            {
                seen.Add(number);
            }

            return seen;
        }, seen => Median(seen ?? []), isDeterministic: true);

        using (var transaction = _connection.BeginTransaction())
        {
            using var create = _connection.CreateCommand();
            create.CommandText = $"CREATE TABLE everything ({string.Join(", ", Columns.Select(c => $"\"{c.Name}\" {(c.Kind == ColumnKind.Number ? "NUMERIC" : "TEXT")}"))})";
            create.ExecuteNonQuery();

            using var insert = _connection.CreateCommand();
            insert.CommandText = $"INSERT INTO everything VALUES ({string.Join(", ", Columns.Select((_, i) => $"$p{i}"))})";
            var cells = Columns.Select((_, i) => insert.Parameters.Add($"$p{i}", SqliteType.Text)).ToList();

            foreach (var row in rows)
            {
                foreach (var (value, i) in row.Select((value, i) => (value, i)))
                {
                    // Whole numbers are kept whole, so that 2024 is never 2024.0
                    var whole = value is double number && number == Math.Floor(number) && Math.Abs(number) < 1e15;
                    cells[i].SqliteType = value is double ? whole ? SqliteType.Integer : SqliteType.Real : SqliteType.Text;
                    cells[i].Value = whole ? (long)(double)value! : value ?? DBNull.Value;
                }

                insert.ExecuteNonQuery();
            }

            transaction.Commit();
        }

        // Without this, SQLite reads the name of a column that isn't there as a text
        raw.sqlite3_db_config(_connection.Handle!, raw.SQLITE_DBCONFIG_DQS_DML, 0, out _);
        raw.sqlite3_limit(_connection.Handle!, raw.SQLITE_LIMIT_LENGTH, 1_000_000);
        raw.sqlite3_progress_handler(_connection.Handle!, 10_000, _onlySoLong, null);
        raw.sqlite3_set_authorizer(_connection.Handle!, _onlyReading, null);
    }

    private static double? Median(List<double> seen)
    {
        if (seen.Count == 0)
        {
            return null;
        }

        seen.Sort();
        return (seen[(seen.Count - 1) / 2] + seen[seen.Count / 2]) / 2;
    }
}
