/// <summary>Readings that were recorded somewhere and are played back in place of the simulation.</summary>
/// <param name="Ticks">How many quarters of a second it has.</param>
/// <param name="Values">For each tick, one reading for each sensor of each line, at <see cref="Plants.Index"/>. NaN where the recording has no row at that tick, or no such sensor.</param>
/// <param name="Pace">How many whole seconds lie between its rows, learnt from the file: the median of the steps between them, and 1 when they are a second or less apart.</param>
/// <param name="Sorted">How many rows came earlier in time than a row before them, and were put in order.</param>
/// <param name="Dropped">How many rows had the same time as another row, and were left out.</param>
/// <param name="Gaps">How many stretches it has without rows that are longer than the wall holds a reading for.</param>
public sealed record Recording(int Ticks, float[] Values, int Pace = 1, int Sorted = 0, int Dropped = 0, int Gaps = 0)
{
    /// <summary>
    /// The tick that a recording's first reading is counted as. The detectors need a while to learn what is normal, so that much of a recording is played before the shift's clock starts,
    /// and its charts are not empty when the wall opens. A recording with rows so far apart that the learning is longer than the pre-roll starts at the pre-roll's beginning.
    /// </summary>
    public int FirstTick => Math.Max(0, Schedule.PreRollTicks - (Sentinel.LearnSeconds + 5) * Pace * Plants.TicksPerSecond);

    /// <summary>The tick after its last reading.</summary>
    public int EndTick => FirstTick + Ticks;

    /// <summary>How many sensors it has readings of.</summary>
    public int Sensors
    {
        get
        {
            var each = Plants.Lines * Plants.PerLine;
            var has = new bool[each];

            for (var i = 0; i < Values.Length; i++)
            {
                has[i % each] |= !float.IsNaN(Values[i]);
            }

            return has.Count(h => h);
        }
    }

    /// <summary>What the page says about how the file was read, or null when there is nothing to say: rows that were sorted or dropped, gaps, and a pace of its own.</summary>
    public string? Notice
    {
        get
        {
            var said = new List<string>();
            var number = CultureInfo.InvariantCulture;

            if (Pace > 1)
            {
                said.Add(string.Create(number, $"This recording has a reading every {Pace} seconds. The detectors judge one reading at a time, and need {Sentinel.LearnSeconds} readings to learn what is normal."));
            }

            if (Sorted > 0)
            {
                said.Add(string.Create(number, $"{Sorted} {(Sorted == 1 ? "row was" : "rows were")} out of order and {(Sorted == 1 ? "was" : "were")} put in order of time."));
            }

            if (Dropped > 0)
            {
                said.Add(string.Create(number, $"{Dropped} {(Dropped == 1 ? "row" : "rows")} had the same time as another row and {(Dropped == 1 ? "was" : "were")} left out."));
            }

            if (Gaps > 0)
            {
                said.Add(string.Create(number, $"{Gaps} {(Gaps == 1 ? "stretch has" : "stretches have")} no rows. The wall shows no readings there, and nothing is found in a gap."));
            }

            return said.Count == 0 ? null : string.Join(' ', said);
        }
    }
}

/// <summary>
/// Reads and writes recordings as CSV. The first column is the time, in seconds or as a date and time written like 2026-03-01 14:05:00, and every other column is one sensor of one line,
/// named <c>L2.vibration</c>: the line's number, a dot, and the sensor's name from <see cref="Gauge"/> in lower case. Sensors may be left out, and a cell may be empty.
/// How far apart the rows are is learnt from the file. A stretch without rows is a gap, in which nothing is found.
/// </summary>
public static partial class Csv
{
    public const int LargestBytes = 2_000_000;
    public const int ShortestSeconds = 240;
    public const int LongestSeconds = 2 * 60 * 60;

    /// <summary>The most rows a file may have: one for every quarter of a second of the longest recording. Counted before any row is read.</summary>
    public const int MostRows = LongestSeconds * Plants.TicksPerSecond + 1;

    /// <summary>The most columns: the time and every sensor of every line.</summary>
    public const int MostColumns = 1 + Plants.Lines * Plants.PerLine;

    /// <summary>The detectors learn from 130 readings and need some more to find anything in.</summary>
    public const int LeastReadings = 200;

    // A value this many chart heights outside a sensor's chart is a slip of the export, and no reading
    private const int FarOutside = 5;

    public static string Column(int line, Gauge gauge) => $"L{(line + 1).ToString(CultureInfo.InvariantCulture)}.{gauge.ToString().ToLowerInvariant()}";

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}", RegexOptions.CultureInvariant)]
    private static partial Regex IsoDate();

    /// <summary>Reads a recording.</summary>
    /// <param name="whyNot">Why it can't be played, in words for the person who uploaded it. It never repeats anything the file said.</param>
    public static Recording? Read(string text, out string? whyNot)
    {
        whyNot = null;

        if (text.Length > LargestBytes)
        {
            whyNot = "That file is too large. A recording can be 2 MB.";
            return null;
        }

        // Every line keeps its number in the file, so that a refusal names the row its person sees in their editor
        var lines = text.Split('\n');
        var first = Array.FindIndex(lines, l => !string.IsNullOrWhiteSpace(l));
        var filled = lines.Count(l => !string.IsNullOrWhiteSpace(l));

        if (first < 0 || filled < 3)
        {
            whyNot = "That file has no rows of readings.";
            return null;
        }

        if (filled - 1 > MostRows)
        {
            whyNot = string.Create(CultureInfo.InvariantCulture, $"That file has more rows than a recording can have. {MostRows} is the most: two hours with a row every quarter of a second.");
            return null;
        }

        var header = lines[first].Trim().TrimStart('\ufeff');
        var separator = header.Contains(';') ? ';' : header.Contains('\t') ? '\t' : ',';
        var head = header.Split(separator, StringSplitOptions.TrimEntries);

        if (head.Length > MostColumns)
        {
            whyNot = string.Create(CultureInfo.InvariantCulture, $"That file has more columns than the wall has sensors. {MostColumns} is the most: the time and {MostColumns - 1} sensors.");
            return null;
        }

        var columns = new int[head.Length];
        var known = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var line = 0; line < Plants.Lines; line++)
        {
            foreach (var sensor in Plants.Sensors)
            {
                known[Column(line, sensor.Gauge)] = Plants.Index(line, sensor.Gauge);
            }
        }

        for (var c = 1; c < head.Length; c++)
        {
            if (!known.TryGetValue(head[c].Trim('"'), out columns[c]))
            {
                // The name is the uploader's own text, so the message gives the column's number and not its name
                whyNot = $"Column {(c + 1).ToString(CultureInfo.InvariantCulture)} is not a sensor the wall knows. Columns are named like {Column(1, Gauge.Vibration)}.";
                return null;
            }
        }

        if (head.Length < 2 || columns.Skip(1).Distinct().Count() != head.Length - 1)
        {
            whyNot = head.Length < 2 ? "That file has a time column and no sensors." : "That file has the same sensor twice.";
            return null;
        }

        var each = Plants.Lines * Plants.PerLine;
        var rows = new List<(double Time, float[] Cells)>(filled);

        for (var r = first + 1; r < lines.Length; r++)
        {
            if (string.IsNullOrWhiteSpace(lines[r]))
            {
                continue;
            }

            var number = (r + 1).ToString(CultureInfo.InvariantCulture);
            var cells = lines[r].Split(separator, StringSplitOptions.TrimEntries);

            if (cells.Length != head.Length)
            {
                whyNot = $"Row {number} does not have a cell for every column.";
                return null;
            }

            if (!TryTime(cells[0].Trim('"'), out var time))
            {
                whyNot = $"Row {number} has a time that can't be read. A time is a number of seconds, or a date and time written like 2026-03-01 14:05:00.";
                return null;
            }

            var row = new float[head.Length - 1];

            for (var c = 1; c < cells.Length; c++)
            {
                var cell = cells[c].Trim('"').Trim();

                if (cell.Length == 0)
                {
                    // No reading of this sensor in this row
                    row[c - 1] = float.NaN;
                    continue;
                }

                if (!float.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out row[c - 1]) || !float.IsFinite(row[c - 1]))
                {
                    whyNot = $"Row {number} has something that is not a number.";
                    return null;
                }

                var sensor = Plants.Sensors[columns[c] % Plants.PerLine];
                var height = sensor.High - sensor.Low;

                if (row[c - 1] < sensor.Low - FarOutside * height || row[c - 1] > sensor.High + FarOutside * height)
                {
                    // The column's name is one of the app's own, so it can be said
                    whyNot = $"Row {number} has a value in column {Column(columns[c] / Plants.PerLine, sensor.Gauge)} that is far outside what that sensor can read.";
                    return null;
                }
            }

            rows.Add((time, row));
        }

        // Rows that an export wrote out of order are put in order, and of rows with the same time the first is kept
        var sorted = 0;
        var latest = double.NegativeInfinity;

        foreach (var (time, _) in rows)
        {
            sorted += time < latest ? 1 : 0;
            latest = Math.Max(latest, time);
        }

        var ordered = rows.Select((row, at) => (row.Time, row.Cells, At: at)).OrderBy(r => r.Time).ThenBy(r => r.At).ToList();
        var kept = new List<(double Time, float[] Cells)>(ordered.Count);

        foreach (var row in ordered)
        {
            if (kept.Count == 0 || row.Time > kept[^1].Time)
            {
                kept.Add((row.Time, row.Cells));
            }
        }

        var dropped = ordered.Count - kept.Count;

        if (kept.Count < 3)
        {
            whyNot = "That file has no rows of readings.";
            return null;
        }

        var seconds = kept[^1].Time - kept[0].Time;

        if (seconds < ShortestSeconds || seconds > LongestSeconds)
        {
            whyNot = seconds < ShortestSeconds ? "That recording is too short. A recording has to be at least four minutes long." : "That recording is too long. Two hours is the most.";
            return null;
        }

        // How far apart the rows are is the file's own: the median of the steps between them
        var steps = kept.Skip(1).Select((row, i) => row.Time - kept[i].Time).Order().ToList();
        var pace = Math.Max(1, (int)Math.Ceiling(steps[steps.Count / 2] - 1e-6));

        if (seconds / pace < LeastReadings)
        {
            whyNot = string.Create(CultureInfo.InvariantCulture,
                $"That recording has too few rows. Its rows are about {pace} seconds apart, and the detectors need {LeastReadings} readings to learn what is normal and find anything, so it has to be at least {(int)Math.Ceiling(LeastReadings * pace / 60.0)} minutes long.");
            return null;
        }

        var ticks = (int)(seconds * Plants.TicksPerSecond) + 1;
        var values = new float[ticks * each];
        Array.Fill(values, float.NaN);

        foreach (var (time, cells) in kept)
        {
            var tick = Math.Min(ticks - 1, (int)Math.Round((time - kept[0].Time) * Plants.TicksPerSecond));

            for (var c = 1; c < head.Length; c++)
            {
                values[tick * each + columns[c]] = cells[c - 1];
            }
        }

        return new Recording(ticks, values, pace, sorted, dropped, steps.Count(s => s > 2.5 * pace));
    }

    private static bool TryTime(string cell, out double seconds)
    {
        if (double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds))
        {
            return double.IsFinite(seconds);
        }

        // Only the one way of writing a date that can't be read two ways: 03/04/2026 is March in one country and April in the next
        if (IsoDate().IsMatch(cell) && DateTimeOffset.TryParse(cell, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var moment))
        {
            seconds = moment.ToUnixTimeMilliseconds() / 1000.0;
            return true;
        }

        return false;
    }

    /// <summary>Writes readings as a file that <see cref="Read"/> takes back.</summary>
    /// <param name="values">For each tick, one reading for each sensor of each line. NaN where there is none.</param>
    public static string Write(ReadOnlySpan<float> values, int ticks)
    {
        var each = Plants.Lines * Plants.PerLine;
        var text = new StringBuilder(ticks * each * 7);
        text.Append("seconds");

        // A sensor that the readings don't have gets no column
        var has = new bool[each];

        for (var i = 0; i < ticks * each; i++)
        {
            has[i % each] |= !float.IsNaN(values[i]);
        }

        for (var i = 0; i < each; i++)
        {
            if (has[i])
            {
                text.Append(',').Append(Column(i / Plants.PerLine, (Gauge)(i % Plants.PerLine)));
            }
        }

        text.Append('\n');

        for (var tick = 0; tick < ticks; tick++)
        {
            var row = values.Slice(tick * each, each);

            var hasAny = false;

            foreach (var value in row)
            {
                hasAny |= !float.IsNaN(value);
            }

            // A tick without any reading is no row
            if (!hasAny)
            {
                continue;
            }

            text.Append((tick / (double)Plants.TicksPerSecond).ToString("0.##", CultureInfo.InvariantCulture));

            for (var i = 0; i < each; i++)
            {
                if (has[i])
                {
                    text.Append(',');

                    if (!float.IsNaN(row[i]))
                    {
                        text.Append(row[i].ToString("0.###", CultureInfo.InvariantCulture));
                    }
                }
            }

            text.Append('\n');
        }

        return text.ToString();
    }
}

/// <summary>Plays a recording. It can't act on the plant it was recorded from, so it takes no orders, and it knows nothing of stops or repairs beyond what its readings show.</summary>
public sealed class ReplayFeed(Recording recording) : IFeed
{
    private int _tick;

    public bool TakesOrders => false;

    public int Pace => recording.Pace;

    public string Kind => "Recording";

    public void Order(Order order)
    {
    }

    public bool Step(Span<float> into, List<FeedNote> notes)
    {
        if (_tick >= recording.Ticks)
        {
            return false;
        }

        var each = Plants.Lines * Plants.PerLine;
        recording.Values.AsSpan(_tick * each, each).CopyTo(into);
        _tick++;
        return true;
    }
}
