public class CsvTests
{
    private static (string Text, float[] Values, int Ticks) Recorded(int seconds, params Fault[] faults)
    {
        var feed = new SimFeed(5, faults);
        var ticks = seconds * Plants.TicksPerSecond;
        var values = new float[ticks * Floor.Each];
        var notes = new List<FeedNote>();

        for (var tick = 0; tick < ticks; tick++)
        {
            feed.Step(values.AsSpan(tick * Floor.Each, Floor.Each), notes);
        }

        return (Csv.Write(values, ticks), values, ticks);
    }

    /// <summary>
    /// A plant as a historian saves it: one row for every second of the simulation, with times so many seconds apart and values written with so many decimals.
    /// With rows ten seconds apart it is a plant in which everything takes ten times as long, so a fault develops over the same number of rows at any pace.
    /// </summary>
    private static string Saved(int rows, int every, int decimals, params Fault[] faults)
    {
        var feed = new SimFeed(5, faults);
        var row = new float[Floor.Each];
        var notes = new List<FeedNote>();
        var text = new StringBuilder("seconds");

        for (var i = 0; i < Floor.Each; i++)
        {
            text.Append(',').Append(Csv.Column(i / Plants.PerLine, (Gauge)(i % Plants.PerLine)));
        }

        text.Append('\n');

        for (var tick = 0; tick < rows * Plants.TicksPerSecond; tick++)
        {
            feed.Step(row, notes);

            if (tick % Plants.TicksPerSecond == 0)
            {
                text.Append((tick / Plants.TicksPerSecond * every).ToString(CultureInfo.InvariantCulture));

                foreach (var value in row)
                {
                    text.Append(',').Append(value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
                }

                text.Append('\n');
            }
        }

        return text.ToString();
    }

    private static Watch Played(Recording recording)
    {
        var watch = new Watch(Feeds.Open(1, 1, recording));
        var readings = new float[Floor.Each];

        while (watch.Step(readings))
        {
        }

        return watch;
    }

    [Fact]
    public void WhatIsWrittenIsReadBackAndFindsTheSameFault()
    {
        var (text, values, ticks) = Recorded(420, Floor.At(Trouble.SlowLeak, line: 2, second: 250));
        var recording = Csv.Read(text, out var whyNot);

        Assert.Null(whyNot);
        Assert.NotNull(recording);
        Assert.Equal(ticks, recording.Ticks);
        Assert.Equal(Floor.Each, recording.Sensors);
        Assert.Equal(1, recording.Pace);
        Assert.Null(recording.Notice);

        for (var i = 0; i < values.Length; i += 97)
        {
            Assert.InRange(recording.Values[i], values[i] - 0.001f, values[i] + 0.001f);
        }

        var watch = Played(recording);
        var finding = Assert.Single(watch.Findings);
        Assert.Equal((2, Gauge.Pressure, Method.Rate), (finding.Line, finding.Gauge, finding.Method));
        Assert.InRange(finding.At, 255, 300);
        Assert.Equal(ticks, watch.Tick);

        // The wall counts a recording's first reading as a later tick, so that its shift clock starts once the detectors have learnt. The finding is the same one, that much later
        var onTheWall = new Watch(Feeds.Open(1, 1, recording), recording.FirstTick);
        var readings = new float[Floor.Each];

        while (onTheWall.Step(readings))
        {
        }

        var later = Assert.Single(onTheWall.Findings);
        Assert.Equal(finding.At + recording.FirstTick / Plants.TicksPerSecond, later.At);
        Assert.Equal(recording.EndTick, onTheWall.Tick);
        Assert.InRange(recording.FirstTick, 1, Schedule.PreRollTicks - Sentinel.BaseSeconds * Plants.TicksPerSecond);
        Assert.Equal(0, recording.FirstTick % Plants.TicksPerSecond);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void ARecordingIsWatchedAtItsOwnPace(int every)
    {
        // A historian that saves a value every ten seconds. The detectors judge one row at a time: a reading that holds until the next row is no dead sensor,
        // and a fault is found from as many rows as it otherwise takes seconds. Before, rows 5 seconds apart found no fault, and rows 11 apart made every sensor "dead"
        const int onset = 300;
        var recording = Csv.Read(Saved(560, every, 3, Floor.At(Trouble.SlowLeak, line: 2, second: onset)), out var whyNot);

        Assert.Null(whyNot);
        Assert.Equal(every, recording!.Pace);

        var watch = Played(recording);
        var finding = Assert.Single(watch.Findings);
        Assert.Equal((2, Gauge.Pressure, Method.Rate), (finding.Line, finding.Gauge, finding.Method));
        Assert.InRange(finding.At, (onset + 5) * every, (onset + 90) * every);

        // The stretch of time it is said with is the recording's own: rows that are ten seconds apart make a minute of rows ten minutes
        Assert.Equal(finding.At - (Sentinel.RateSeconds - 1) * every, finding.From);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(12)]
    public void AHealthyRecordingWithRowsFarApartGivesNoFinding(int every) => Assert.Empty(Played(Csv.Read(Saved(560, every, 3), out _)!).Findings);

    [Fact]
    public void ReadingsWithOneDecimalAreNotDeadSensors()
    {
        // A temperature written with one decimal repeats its value for seconds on end. How long a sensor repeats is learnt from the sensor itself
        var watch = Played(Csv.Read(Saved(900, 1, 1), out var whyNot)!);

        Assert.Null(whyNot);
        Assert.DoesNotContain(watch.Findings, f => f.Method == Method.FlatLine);
    }

    [Fact]
    public void AGapIsAGapAndRowsOutOfOrderAreSortedAndCounted()
    {
        var lines = Saved(900, 1, 3).Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();

        // Rows 400 to 459 are missing, two rows have swapped places, and one row is there twice
        lines.RemoveRange(401, 60);
        (lines[100], lines[101]) = (lines[101], lines[100]);
        lines.Insert(200, lines[200]);
        var recording = Csv.Read(string.Join('\n', lines) + "\n", out var whyNot);

        Assert.Null(whyNot);
        Assert.Equal((1, 1, 1, 1), (recording!.Pace, recording.Sorted, recording.Dropped, recording.Gaps));
        Assert.Contains("1 row was out of order", recording.Notice, StringComparison.Ordinal);

        // In the gap the wall has no readings, after holding the last one for a moment, and the detectors read nothing into it: no dead sensor, no finding
        var watch = new Watch(new ReplayFeed(recording));
        var readings = new float[Floor.Each];

        while (watch.Step(readings))
        {
            if (watch.Tick == 430 * Plants.TicksPerSecond)
            {
                Assert.All(readings, r => Assert.True(float.IsNaN(r)));
            }

            if (watch.Tick == 401 * Plants.TicksPerSecond || watch.Tick == 470 * Plants.TicksPerSecond)
            {
                Assert.All(readings, r => Assert.False(float.IsNaN(r)));
            }
        }

        Assert.Empty(watch.Findings);
    }

    [Fact]
    public void ALineThatStopsInARecordingIsAStopAndNoAlarm()
    {
        // A real line that stops reads zero speed, zero flow and no pressure. That is a stop: no alarm, and no dead sensor, however long the zeros repeat
        var lines = Saved(900, 1, 3).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var head = lines[0].Split(',');
        var text = new StringBuilder(lines[0]).Append('\n');

        for (var r = 1; r < lines.Length; r++)
        {
            var cells = lines[r].Split(',');

            if (r is > 400 and <= 520)
            {
                foreach (var gauge in new[] { Gauge.Speed, Gauge.Power, Gauge.Vibration, Gauge.Pressure, Gauge.CoolantFlow, Gauge.Rejects, Gauge.FilterDrop })
                {
                    cells[Array.IndexOf(head, Csv.Column(1, gauge))] = "0.000";
                }
            }

            text.Append(string.Join(',', cells)).Append('\n');
        }

        var watch = Played(Csv.Read(text.ToString(), out var whyNot)!);

        Assert.Null(whyNot);
        Assert.Empty(watch.Findings);
        Assert.Equal([Told.Halted, Told.Restarted], watch.Log.Where(e => e.Line == 1).Select(e => e.Told!.Value));
        Assert.InRange(watch.Log[0].Second, 400, 405);
        Assert.False(watch.LineOf(1).IsStopped);
    }

    [Fact]
    public void ARecordingMayLackSensorsAndComeAtItsOwnPace()
    {
        // One row every two seconds, two sensors of one line, times as dates, cells in quotes, and an empty line in the middle
        var text = new StringBuilder("time;L2.vibration;L2.speed\n");
        var start = new DateTimeOffset(2026, 3, 1, 23, 58, 0, TimeSpan.Zero);

        for (var i = 0; i <= 450; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"\"{start.AddSeconds(i * 2):yyyy-MM-dd HH:mm:ss}\";\"{2.8 + i % 7 * 0.01:0.###}\";{60 + i % 5 * 0.1:0.###}\n{(i == 200 ? "\n" : "")}");
        }

        var recording = Csv.Read(text.ToString(), out var whyNot);

        Assert.Null(whyNot);
        Assert.Equal(2, recording!.Sensors);
        Assert.Equal(2, recording.Pace);
        Assert.Equal(900 * Plants.TicksPerSecond + 1, recording.Ticks);

        // A row is a reading at its own tick, and no reading between two rows: the wall holds it there, and the detectors are not told that the sensor stood still
        Assert.Equal(2.80f, recording.Values[Plants.Index(1, Gauge.Vibration)], 3);
        Assert.True(float.IsNaN(recording.Values[4 * Floor.Each + Plants.Index(1, Gauge.Vibration)]));
        Assert.Equal(2.81f, recording.Values[8 * Floor.Each + Plants.Index(1, Gauge.Vibration)], 3);
        Assert.True(float.IsNaN(recording.Values[Plants.Index(0, Gauge.Vibration)]));

        var watch = new Watch(new ReplayFeed(recording));
        var readings = new float[Floor.Each];

        while (watch.Step(readings))
        {
        }

        // Sensors that are not there are no findings, and nothing is said of them: the sheet for answers has only the two that are
        Assert.Empty(watch.Findings);
        Assert.True(watch.Has(1, Gauge.Vibration));
        Assert.False(watch.Has(1, Gauge.Pressure));
        var sheet = Answers.Of(watch);
        Assert.Contains("[vibration]", sheet.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("hydraulic pressure", sheet.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(" 0.0 ", sheet.Text, StringComparison.Ordinal);
        Assert.NotNull(Answers.WhyNot("Line 2 hydraulic pressure is 0.0 bar.", sheet));
        Assert.NotNull(Answers.WhyNot("Line 1 spindle vibration is 0.00 millimetres a second.", sheet));
    }

    [Theory]
    [InlineData("seconds,L1.speed\n", "no rows")]
    [InlineData("seconds,L1.speed\n0,60\n1,60\n2,60\n", "too short")]
    [InlineData("seconds,L9.speed\n0,60\n150,60\n300,60\n", "Column 2")]
    [InlineData("seconds,L1.torque\n0,60\n150,60\n300,60\n", "Column 2")]
    [InlineData("seconds,L1.speed,L1.speed\n0,60,60\n150,60,60\n300,60,60\n", "twice")]
    [InlineData("seconds\n0\n150\n300\n", "no sensors")]
    [InlineData("seconds,L1.speed\n0,60\n\n150,sixty\n300,60\n", "Row 4")]
    [InlineData("seconds,L1.speed\n0,60\n150,NaN\n300,60\n", "Row 3")]
    [InlineData("seconds,L1.speed\n0,60\n150\n300,60\n", "Row 3")]
    [InlineData("seconds,L1.speed\n0,60\n150,60\n90000,60\n", "too long")]
    [InlineData("seconds,L1.speed\n0,60\n150,60\n300,60\n", "too few rows")]
    [InlineData("seconds,L1.speed,L2.vibration\n0,60,2.8\n150,60,1e30\n300,60,2.8\n", "L2.vibration")]
    [InlineData("time,L1.speed\n03/04/2026 10:00,60\n03/04/2026 10:05,60\n03/04/2026 10:09,60\n", "2026-03-01")]
    public void AFileThatIsNoRecordingIsRefusedWithAReasonThatSaysWhatIsWrong(string text, string says)
    {
        Assert.Null(Csv.Read(text, out var whyNot));

        // wording: the row, the column or the limit that the person has to find in their file is the message's use
        Assert.Contains(says, whyNot, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCapsOnRowsAndColumnsAreHeldBeforeAnyRowIsRead()
    {
        // More rows than two hours at four a second, with rubbish in every one: the refusal is about the count, so no row was parsed
        var rows = new StringBuilder("seconds,L1.speed\n");

        for (var i = 0; i <= Csv.MostRows; i++)
        {
            rows.Append("x\n");
        }

        Assert.Null(Csv.Read(rows.ToString(), out var whyNot));
        Assert.Contains(Csv.MostRows.ToString(CultureInfo.InvariantCulture), whyNot, StringComparison.Ordinal);

        var columns = "seconds" + string.Concat(Enumerable.Range(0, Csv.MostColumns).Select(i => $",c{i}")) + "\nx\nx\nx\n";
        Assert.Null(Csv.Read(columns, out whyNot));
        Assert.Contains(Csv.MostColumns.ToString(CultureInfo.InvariantCulture), whyNot, StringComparison.Ordinal);

        Assert.Null(Csv.Read(new string('1', Csv.LargestBytes + 1), out whyNot));
        Assert.NotNull(whyNot);
    }

    [Fact]
    public void ARefusalDoesNotRepeatWhatTheFileSaid()
    {
        Csv.Read("seconds,<script>alert(1)</script>\n0,60\n150,60\n300,60\n", out var whyNot);

        Assert.DoesNotContain("script", whyNot, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheFileThatThePageSavesHasTheColumnNamesThatTheUploadKnows()
    {
        // The page builds a saved file's column names from the sensors' keys that the server sends it (store.ts, "gauges"), which are these.
        // Csv.Read knows a column by the same name, so what is saved on one wall can be uploaded on another
        foreach (var sensor in Plants.Sensors)
        {
            Assert.Equal($"L2.{Answers.Key(sensor.Gauge)}", Csv.Column(1, sensor.Gauge));
        }
    }
}
