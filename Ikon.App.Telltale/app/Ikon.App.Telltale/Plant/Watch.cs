/// <summary>How far a finding has got.</summary>
public enum Stage
{
    /// <summary>A detector found it, well inside the alarm limit.</summary>
    Early,

    /// <summary>It is more than half-way to the alarm limit.</summary>
    Rising,

    /// <summary>A reading is past its alarm limit.</summary>
    Alarm,
}

/// <summary>How a finding ended.</summary>
public enum Ending
{
    None,

    /// <summary>The readings are back at what is normal for the operating state they were found in, and nobody had gone to look.</summary>
    Cleared,

    /// <summary>The same, after somebody looked or something was changed.</summary>
    Fixed,

    /// <summary>Somebody stopped the line.</summary>
    Stopped,

    /// <summary>The line tripped at an alarm limit.</summary>
    Tripped,

    /// <summary>The shift ended with it open.</summary>
    Handover,
}

/// <summary>Another sensor of the same part that has left its level too.</summary>
/// <param name="AtSpeed">The line speed that <paramref name="Normal"/> is for.</param>
public sealed record Also(Gauge Gauge, double Normal, double AtSpeed)
{
    public double Now { get; set; }

    /// <summary>False while the line runs at another speed than <see cref="AtSpeed"/>: its reading then can't be held against <see cref="Normal"/>, and nothing is said about it.</summary>
    public bool IsComparable { get; set; } = true;
}

/// <summary>One thing going wrong on one part of one line, from the second a detector found it to its end. Every figure that is shown or said about it is here.</summary>
public sealed class Finding
{
    public required int Id { get; init; }
    public required int Line { get; init; }
    /// <summary>The sensor it is about. Of two probes that drift apart, the one that is farther from where both should be.</summary>
    public required Gauge Gauge { get; set; }
    public required Method Method { get; init; }

    /// <summary>The first second of the readings that triggered it, and the second it triggered.</summary>
    public required int From { get; init; }
    public required int At { get; init; }

    /// <summary>What the reading normally is, as it was when this was found: for <see cref="Method.Twin"/> the gap between the two sensors, for <see cref="Method.FlatLine"/> the value the sensor stands at.</summary>
    public required double Normal { get; init; }
    public required double Scatter { get; init; }
    public required double Slope { get; init; }
    public required double AtSpeed { get; init; }
    public double BaseSpeed { get; init; }
    public double SpreadSpeed { get; init; }

    public required Part Part { get; init; }

    /// <summary>The reading now: the mean of the last ten samples. For a sensor that stands still, the value it stands at.</summary>
    public double Now { get; set; }

    /// <summary>What it would be now if nothing were wrong. NaN while <see cref="IsHeld"/>.</summary>
    public double Expected { get; set; }

    /// <summary>For <see cref="Method.Twin"/>: the gap between the two sensors now.</summary>
    public double Gap { get; set; }

    /// <summary>How fast the reading moves now, a second.</summary>
    public double Rate { get; set; }

    /// <summary>Whether the line has a speed sensor at all.</summary>
    public bool HasSpeed { get; set; } = true;

    public bool IsSpeedSteady { get; set; } = true;

    /// <summary>
    /// The line runs in another operating state than the one this was found in (it was slowed, or put back to full speed), and what is normal in the new state is not known.
    /// Nothing is then said about how far the reading is from normal, and the finding does not end as "back to normal": a slower line reads lower without being any better.
    /// </summary>
    public bool IsHeld { get; set; }

    /// <summary>The change in percent as it was when it could last be measured, which is what is said while <see cref="IsHeld"/>.</summary>
    public double LastPercent { get; set; }

    /// <summary>Seconds until a reading of this finding reaches its alarm limit if it goes on as in the last minute, or null when none is heading for one.</summary>
    public int? ToLimit { get; set; }

    /// <summary>The sensor that <see cref="ToLimit"/> is of: the one that is nearest to its alarm limit, which need not be <see cref="Gauge"/>.</summary>
    public Gauge? NearLimit { get; set; }

    /// <summary>The sensor whose reading reached its alarm limit, and that limit. A clogging filter is found on its pressure drop, and the coolant flow trips the line.</summary>
    public Gauge? AtLimit { get; set; }
    public double LimitReached { get; set; }

    /// <summary>How many of its normal spreads the measure is away from normal now. NaN where that says nothing: a sensor that stands still, a reading past its limit, a finding that is held.</summary>
    public double Spreads { get; set; } = double.NaN;

    public Stage Stage { get; set; }
    public List<Also> Also { get; } = [];

    public string? AckBy { get; set; }

    /// <summary>Who is looking now, or sent somebody who is. Null once the look is over.</summary>
    public string? LookBy { get; set; }

    /// <summary>Whoever is named by <see cref="LookBy"/> sent somebody, and did not go themselves.</summary>
    public bool IsSent { get; set; }

    /// <summary>Somebody has been to look at it.</summary>
    public bool WasLooked { get; set; }
    public bool IsMended { get; set; }
    public Ending End { get; set; }
    public int EndAt { get; set; }

    /// <summary>The likely cause that the shift lead picked from <c>Causes.Of</c>, or -1.</summary>
    public int Cause { get; set; } = -1;

    public int Calm { get; set; }

    public bool IsOpen => End == Ending.None;

    public double Change => Method == Method.Twin ? Gap - Normal : IsHeld || Method == Method.FlatLine ? 0 : Now - Expected;

    /// <summary>The change as a share of what is normal, in percent, or 0 where a share says nothing (a gap between two probes, a finding that is held).</summary>
    public double Percent => Method is Method.Twin or Method.FlatLine || IsHeld || Math.Abs(Expected) < 1e-6 ? 0 : Change / Expected * 100;
}

/// <summary>What a line of the shift log is about.</summary>
public enum Happened
{
    Found,
    Rising,
    Alarm,
    Acknowledged,
    Looking,
    SentToLook,
    Did,
    Plant,
    Ended,
}

/// <summary>One line of the shift log. It holds figures and ids, never words: <c>Words.Entry</c> makes the sentence, with the name that the person has now.</summary>
/// <param name="By">The user id of whoever did it. Empty when nobody did, or when they have deleted their data.</param>
/// <param name="DuringStop">For what the plant reports was put right: it was done while the line stood, and not by somebody who went to look while it ran.</param>
public sealed record Entry(int Second, int Line, Happened What, int Finding = 0, Gauge? Gauge = null, string By = "", Deed? Deed = null, Told? Told = null, Ending Ending = Ending.None, Method Method = Method.Limit, double Now = 0, double Change = 0,
    double Percent = 0, int Lasted = 0, double Spreads = 0, bool DuringStop = false);

/// <summary>What a person did, as it is kept, so that a plant can be played again to the same state.</summary>
public enum Act
{
    Acknowledge,
    Looking,
    SendToLook,
    Slow,
    FullSpeed,
    Stop,
}

/// <param name="Tick">The tick before which it took effect.</param>
/// <param name="Finding">For <see cref="Act.Acknowledge"/>: which finding.</param>
/// <param name="Order">Counts what was pressed in the shift, so that two things pressed before the same tick are played again in the order they were pressed in.</param>
public sealed record Taken(int Tick, Act Act, int Line, int Finding, string By, int Order = 0);

/// <summary>What the watch has to tell since it was last asked: these are what the shift lead says aloud.</summary>
public readonly record struct News(Finding Finding, Stage Stage);


/// <summary>
/// Watches a feed: runs the detectors, keeps each finding from its first sign to its end, and writes the shift log. It has no clock of its own and no dice: the same feed and the same
/// things taken at the same ticks give the same findings and the same log.
/// </summary>
public sealed class Watch
{
    /// <summary>A finding whose readings have been back inside their band for this many samples has ended.</summary>
    public const int CalmSeconds = 20;

    // A line whose speed reads next to nothing for this many samples stands, whether or not the feed said so
    private const int IdleSeconds = 3;

    private const int Each = Plants.Lines * Plants.PerLine;

    private readonly IFeed _feed;
    private readonly int _pace;
    private readonly int _sampleTicks;
    private readonly int _holdTicks;
    private readonly Sentinel[] _sentinels = new Sentinel[Plants.Lines];
    private readonly float[] _row = new float[Each];
    private readonly float[] _sums = new float[Each];
    private readonly int[] _counts = new int[Each];
    private readonly float[] _first = new float[Each];
    private readonly bool[] _isStill = new bool[Each];
    private readonly float[] _held = new float[Each];
    private readonly int[] _heldAt = new int[Each];
    private readonly int[] _past = new int[Each];
    private readonly int[] _idle = new int[Plants.Lines];
    private readonly List<FeedNote> _notes = [];
    private readonly List<Signal> _signals = [];
    private readonly List<Finding> _findings = [];
    private readonly List<Entry> _log = [];
    private readonly List<News> _news = [];
    private readonly LineState[] _lines = new LineState[Plants.Lines];
    private bool _isClosed;

    public sealed class LineState
    {
        public bool IsSlowed { get; set; }
        public bool IsStopped { get; set; }
        public bool IsTripped { get; set; }

        /// <summary>The line stands by what its readings say, and the feed did not report a stop. It counts as running again when its readings say so.</summary>
        public bool IsStoppedByReadings { get; set; }

        /// <summary>The second by which somebody who went to look reports back, or -1.</summary>
        public int LookUntil { get; set; } = -1;

        /// <summary>The second at which a stopped line starts again, or -1 when the feed does not say.</summary>
        public int StoppedUntil { get; set; } = -1;
    }

    /// <param name="firstTick">What the first reading's tick is counted as, a whole second. A shift's clock starts at <see cref="Schedule.PreRollTicks"/>, so a feed that has less than a pre-roll before it starts later.</param>
    public Watch(IFeed feed, int firstTick = 0)
    {
        _feed = feed;
        _pace = Math.Max(1, feed.Pace);
        _sampleTicks = _pace * Plants.TicksPerSecond;

        // A reading holds on the wall until the next one is due and a little longer. After that the wall has no reading, which is a gap and no dead sensor
        _holdTicks = (int)Math.Ceiling(2.5 * _sampleTicks);
        Tick = firstTick - firstTick % Plants.TicksPerSecond;
        Array.Fill(_heldAt, int.MinValue / 2);

        for (var i = 0; i < _sentinels.Length; i++)
        {
            _sentinels[i] = new Sentinel(_pace);
            _lines[i] = new LineState();
        }
    }

    public int Tick { get; private set; }

    public int Second => Tick / Plants.TicksPerSecond;

    public bool IsOver { get; private set; }

    public IReadOnlyList<Finding> Findings => _findings;

    public IEnumerable<Finding> Open => _findings.Where(f => f.IsOpen);

    public IReadOnlyList<Entry> Log => _log;

    public LineState LineOf(int line) => _lines[line];

    public bool TakesOrders => _feed.TakesOrders;

    /// <summary>How many seconds one sample of the detectors stands for.</summary>
    public int Pace => _pace;

    public bool IsSteady(int line) => _sentinels[line].IsSteady;

    /// <summary>Whether a line has a sensor at all. A recording may lack sensors, and nothing is said about one that is not there.</summary>
    public bool Has(int line, Gauge gauge) => _sentinels[line].Has(gauge);

    /// <summary>The mean of a sensor's last ten samples, or NaN when it has none.</summary>
    public double Now(int line, Gauge gauge) => _sentinels[line].Now(gauge);

    /// <summary>What there is to say since this was last called.</summary>
    public IReadOnlyList<News> TakeNews()
    {
        News[] news = [.. _news];
        _news.Clear();
        return news;
    }

    /// <summary>The next quarter of a second.</summary>
    /// <param name="readings">Gets the reading of every sensor as the wall draws it: the newest one while it is fresh, and NaN where there is none.</param>
    /// <returns>False when the feed has ended.</returns>
    public bool Step(Span<float> readings)
    {
        if (IsOver || !_feed.Step(_row, _notes))
        {
            IsOver = true;
            return false;
        }

        var phase = Tick % _sampleTicks;

        for (var i = 0; i < Each; i++)
        {
            if (phase == 0)
            {
                _sums[i] = 0;
                _counts[i] = 0;
                _isStill[i] = true;
            }

            var reading = _row[i];

            if (float.IsNaN(reading))
            {
                readings[i] = Tick - _heldAt[i] <= _holdTicks ? _held[i] : float.NaN;
                continue;
            }

            if (_counts[i] == 0)
            {
                _first[i] = reading;
            }

            _sums[i] += reading;
            _counts[i]++;
            _isStill[i] &= reading == _first[i];
            _held[i] = reading;
            _heldAt[i] = Tick;
            readings[i] = reading;
        }

        Tick++;

        if (Tick % _sampleTicks == 0)
        {
            EndSample();
        }

        return true;
    }

    private void EndSample()
    {
        var second = Second;

        for (var i = 0; i < Each; i++)
        {
            _sums[i] = _counts[i] == 0 ? float.NaN : _sums[i] / _counts[i];
        }

        // What the plant says about itself comes first: a line that tripped ends its findings before anything new is looked for
        foreach (var note in _notes)
        {
            Hear(note, second);
        }

        _notes.Clear();

        for (var line = 0; line < Plants.Lines; line++)
        {
            var means = _sums.AsSpan(line * Plants.PerLine, Plants.PerLine);
            var state = _lines[line];
            var sentinel = _sentinels[line];
            _signals.Clear();
            sentinel.Sample(means, _isStill.AsSpan(line * Plants.PerLine, Plants.PerLine), second, _signals, isClean: !state.IsStopped && !_findings.Any(f => f.IsOpen && f.Line == line));
            Standing(line, second);

            if (state.LookUntil >= 0 && state.LookUntil <= second)
            {
                // Nobody reported back, as on a recording: the look is over all the same
                LookIsOver(line);
            }

            foreach (var signal in _signals)
            {
                Take(line, signal, second);
            }

            Limits(line, means, second);

            foreach (var finding in _findings)
            {
                if (finding.IsOpen && finding.Line == line)
                {
                    Follow(finding, second);
                }
            }
        }
    }

    /// <summary>A feed that reports nothing about its plant still shows when a line stands: its speed reads next to nothing. That is a stop, and no alarm.</summary>
    private void Standing(int line, int second)
    {
        var state = _lines[line];
        _idle[line] = _sentinels[line].IsRunning ? 0 : _idle[line] + 1;

        if (_idle[line] >= IdleSeconds && !state.IsStopped)
        {
            state.IsStopped = state.IsStoppedByReadings = true;
            state.StoppedUntil = -1;
            state.LookUntil = -1;
            Write(new Entry(second, line, Happened.Plant, Told: Told.Halted));

            foreach (var open in _findings.Where(f => f.IsOpen && f.Line == line && f.Method != Method.FlatLine).ToList())
            {
                End(open, Ending.Stopped, second);
            }
        }
        else if (state.IsStoppedByReadings && _sentinels[line].IsRunning)
        {
            state.IsStopped = state.IsStoppedByReadings = state.IsSlowed = false;
            Write(new Entry(second, line, Happened.Plant, Told: Told.Restarted));
        }
    }

    private void LookIsOver(int line)
    {
        _lines[line].LookUntil = -1;

        foreach (var finding in _findings.Where(f => f.Line == line))
        {
            finding.LookBy = null;
        }
    }

    private Finding? OpenOn(int line, Part part) => _findings.FirstOrDefault(f => f.IsOpen && f.Line == line && f.Part == part && f.Method != Method.FlatLine);

    private void Take(int line, Signal signal, int second)
    {
        var sensor = Plants.Of(signal.Gauge);

        if (signal.Method == Method.FlatLine)
        {
            if (!_findings.Any(f => f.IsOpen && f.Line == line && f.Method == Method.FlatLine && f.Gauge == signal.Gauge))
            {
                Begin(line, signal, sensor.Part, second);
            }

            return;
        }

        // A line that stands is not judged by what it read while it ran
        if (_lines[line].IsStopped)
        {
            return;
        }

        // Falling quality is a consequence: it belongs to whatever is already going wrong on the line
        var open = OpenOn(line, sensor.Part) ?? (sensor.Part == Part.Quality ? _findings.FirstOrDefault(f => f.IsOpen && f.Line == line && f.Method != Method.FlatLine) : null);

        if (open == null)
        {
            Begin(line, signal, sensor.Part, second);
        }
        else if (open.Gauge != signal.Gauge && open.Also.All(a => a.Gauge != signal.Gauge) && !(open.Method == Method.Twin && sensor.Twin == open.Gauge))
        {
            open.Also.Add(new Also(signal.Gauge, signal.Normal, signal.AtSpeed) { Now = _sentinels[line].Now(signal.Gauge) });
        }
    }

    private Finding Begin(int line, Signal signal, Part part, int second)
    {
        var finding = new Finding
        {
            Id = _findings.Count + 1,
            Line = line,
            Gauge = signal.Gauge,
            Method = signal.Method,
            From = Math.Max(0, signal.From),
            At = second,
            Normal = signal.Normal,
            Scatter = signal.Scatter,
            Slope = signal.Method == Method.Relation ? signal.Slope : 0,
            AtSpeed = signal.AtSpeed,
            BaseSpeed = signal.BaseSpeed,
            SpreadSpeed = signal.SpreadSpeed,
            Part = part,
            Now = signal.Normal,
            Spreads = signal.Method is Method.FlatLine or Method.Limit ? double.NaN : signal.Sigmas,
        };

        _findings.Add(finding);
        Measure(finding);
        Write(new Entry(second, line, Happened.Found), finding);

        if (signal.Method != Method.Limit)
        {
            _news.Add(new News(finding, Stage.Early));
        }

        return finding;
    }

    /// <summary>A reading that is past its alarm limit for a sample is an alarm, whatever the detectors made of it.</summary>
    private void Limits(int line, ReadOnlySpan<float> means, int second)
    {
        // A stopped line raises no alarm: when it tripped, the plant has already reported that itself, and a line that was stopped reads zero flow without anything being wrong
        if (_lines[line].IsStopped || !_sentinels[line].IsRunning)
        {
            return;
        }

        for (var g = 0; g < Plants.PerLine; g++)
        {
            var sensor = Plants.Sensors[g];
            var isPast = means[g] > sensor.AlarmHigh || means[g] < sensor.AlarmLow;
            ref var past = ref _past[line * Plants.PerLine + g];
            past = isPast ? past + 1 : float.IsNaN(means[g]) ? past : 0;

            if (!isPast || past != 1)
            {
                continue;
            }

            var reached = (means[g] > sensor.AlarmHigh ? sensor.AlarmHigh : sensor.AlarmLow)!.Value;
            var finding = OpenOn(line, sensor.Part) ?? _findings.FirstOrDefault(f => f.IsOpen && f.Line == line && f.Method != Method.FlatLine && (f.Gauge == sensor.Gauge || f.Also.Any(a => a.Gauge == sensor.Gauge)))
                ?? Begin(line, new Signal(sensor.Gauge, Method.Limit, second - _pace, second, reached, 0, 0, means[(int)Gauge.Speed], 0), sensor.Part, second);

            if (finding.Stage != Stage.Alarm)
            {
                AtItsLimit(finding, sensor.Gauge, reached, second);
            }
        }
    }

    /// <summary>A finding is an alarm from here on, and it keeps which sensor reached its limit: that one is named when the alarm is said, which need not be the sensor the finding was found on.</summary>
    private void AtItsLimit(Finding finding, Gauge gauge, double limit, int second)
    {
        finding.Stage = Stage.Alarm;
        finding.AtLimit = gauge;
        finding.LimitReached = limit;
        Write(new Entry(second, finding.Line, Happened.Alarm, Gauge: gauge), finding);
        _news.Add(new News(finding, Stage.Alarm));
    }

    /// <summary>Brings a finding's figures up to date from the readings.</summary>
    private void Measure(Finding finding)
    {
        var sentinel = _sentinels[finding.Line];

        if (finding.Method == Method.Twin && Plants.Of(finding.Gauge) is { Twin: { } pair, AlarmLow: { } low, AlarmHigh: { } high })
        {
            var middle = (low + high) / 2.0;

            // With a margin, so that the two don't take turns while they are as far out as each other
            if (Math.Abs(sentinel.Now(pair) - middle) > Math.Abs(sentinel.Now(finding.Gauge) - middle) + 0.5)
            {
                finding.Gauge = pair;
            }
        }

        var sensor = Plants.Of(finding.Gauge);
        var g = (int)finding.Gauge;
        var hasSpeed = sentinel.Has(Gauge.Speed);
        var speed = hasSpeed ? sentinel.Now(Gauge.Speed) : 1;
        var isSameState = !hasSpeed || Math.Abs(speed - finding.AtSpeed) <= Sentinel.StateStep * Math.Max(1, Math.Abs(finding.AtSpeed));
        var scatter = Math.Max(finding.Scatter, Sentinel.Floor(sensor));
        var reach = 0.0;

        // A sensor that stands still keeps the value it stands at, also while it is being changed
        if (finding.Method != Method.FlatLine && sentinel.Now(finding.Gauge) is var now && !double.IsNaN(now))
        {
            finding.Now = now;
        }

        finding.Rate = sentinel.RateOf(finding.Gauge);
        finding.HasSpeed = hasSpeed;
        finding.IsSpeedSteady = hasSpeed && Math.Abs(speed - finding.AtSpeed) <= 0.03 * Math.Max(1, Math.Abs(finding.AtSpeed));
        finding.IsHeld = false;

        switch (finding.Method)
        {
            case Method.Relation or Method.Baseline when isSameState:
                finding.Expected = finding.Normal + finding.Slope * (speed - finding.AtSpeed);

                // The same allowance as the detector makes: a line fitted to speeds that hardly differed says less the further the speed is from them
                reach = finding.Method == Method.Relation ? (speed - finding.BaseSpeed) * (speed - finding.BaseSpeed) / Math.Max(finding.SpreadSpeed, 1e-9) : 0;
                break;
            case Method.Relation or Method.Baseline when sentinel.IsSettled && sentinel.KnownAt(speed) is { } known && !double.IsNaN(known.Mean[g]):
                // The line has run at this speed before with nothing wrong, so what is normal here is known
                finding.Expected = known.Mean[g] + known.Slope[g] * (speed - known.Speed);
                scatter = Math.Max(known.Scatter[g], Sentinel.Floor(sensor));
                break;
            case Method.Relation or Method.Baseline:
                // Another operating state, whose normal nobody has measured. A slower line reads lower, and that says nothing about the fault
                finding.IsHeld = true;
                finding.Expected = double.NaN;
                break;
            case Method.Twin:
                var twin = sensor.Twin!.Value;
                var (a, b) = finding.Gauge < twin ? (finding.Gauge, twin) : (twin, finding.Gauge);
                finding.Gap = sentinel.Now(a) - sentinel.Now(b);
                finding.Expected = finding.Now;
                break;
            default:
                finding.Expected = finding.Normal;
                break;
        }

        finding.Spreads = finding.Method is Method.FlatLine or Method.Limit || finding.IsHeld ? double.NaN : finding.Change / (scatter * Math.Sqrt(ShortSpread * ShortSpread + reach));

        if (!finding.IsHeld && finding.Method is Method.Relation or Method.Baseline)
        {
            finding.LastPercent = finding.Percent;
        }

        finding.ToLimit = null;
        finding.NearLimit = null;

        if (finding.Method != Method.FlatLine)
        {
            Towards(finding, finding.Gauge, finding.Now, finding.Rate);
        }

        foreach (var also in finding.Also)
        {
            var other = Plants.Of(also.Gauge);
            also.Now = sentinel.Now(also.Gauge);

            // A sensor that is watched by how fast it moves, or against its twin, reads the same at any line speed
            also.IsComparable = !hasSpeed || other.Watch is not (Method.Relation or Method.Baseline) || Math.Abs(speed - also.AtSpeed) <= Sentinel.StateStep * Math.Max(1, Math.Abs(also.AtSpeed));
            Towards(finding, also.Gauge, also.Now, sentinel.RateOf(also.Gauge));
        }
    }

    /// <summary>Whichever sensor of a finding is heading for its alarm limit soonest is the one whose time to the limit is told.</summary>
    private static void Towards(Finding finding, Gauge gauge, double now, double rate)
    {
        var sensor = Plants.Of(gauge);
        var limit = rate > 0 ? sensor.AlarmHigh : sensor.AlarmLow;

        if (limit == null || Math.Abs(rate) <= 1e-9 || double.IsNaN(now))
        {
            return;
        }

        var seconds = (limit.Value - now) / rate;

        if (seconds is > 0 and < 3600 && (finding.ToLimit == null || seconds < finding.ToLimit))
        {
            finding.ToLimit = (int)seconds;
            finding.NearLimit = gauge;
        }
    }

    private static double ShortSpread => 1.5 / Math.Sqrt(Sentinel.ShortSeconds);

    private void Follow(Finding finding, int second)
    {
        if (finding.At == second)
        {
            return;
        }

        Measure(finding);
        var sentinel = _sentinels[finding.Line];
        var sensor = Plants.Of(finding.Gauge);
        var needed = CalmSeconds;
        bool isCalm;

        if (finding.Method == Method.FlatLine)
        {
            // It ends in the first seconds in which the sensor moves again, whatever the line does meanwhile
            isCalm = sentinel.IsMoving(finding.Gauge);
            needed = 2;
        }
        else if (finding.Method == Method.Limit)
        {
            isCalm = sentinel.IsRunning && !(finding.Now > sensor.AlarmHigh || finding.Now < sensor.AlarmLow);
        }
        else
        {
            // Only against what is normal in the operating state the line is in. While that is not known the finding stays open
            isCalm = sentinel.IsRunning && !finding.IsHeld && Math.Abs(finding.Spreads) < Sentinel.Band;

            // Half-way from normal to the alarm limit, on the sensor itself or on another of its part
            if (finding.Stage == Stage.Early && Share(finding) >= 0.5)
            {
                finding.Stage = Stage.Rising;
                Write(new Entry(second, finding.Line, Happened.Rising), finding);
                _news.Add(new News(finding, Stage.Rising));
            }

            if (finding.IsHeld && finding.IsMended && sentinel.IsSteady)
            {
                // The plant reported the repair, and since then the detectors have learnt this state anew and found nothing in it
                End(finding, Ending.Fixed, second);
                return;
            }
        }

        finding.Calm = isCalm ? finding.Calm + 1 : 0;

        if (finding.Calm >= needed)
        {
            var isStanding = finding.Method == Method.FlatLine && _lines[finding.Line].IsStopped;
            End(finding, finding.IsMended || finding.WasLooked ? Ending.Fixed : isStanding ? Ending.Stopped : Ending.Cleared, second);
        }
    }

    /// <summary>How much of the way from normal to its alarm limit a finding has gone, 0 to 1 and beyond: on its own sensor, or on another sensor of its part that is further.</summary>
    public static double Share(Finding finding)
    {
        var most = 0.0;

        if (!finding.IsHeld && finding.Method != Method.FlatLine)
        {
            var sensor = Plants.Of(finding.Gauge);

            // Of two probes that drift apart, the one that left its level is followed, and its normal is the middle between its limits, where the dryer is held
            var normal = finding.Method == Method.Twin && sensor is { AlarmLow: { } low, AlarmHigh: { } high } ? (low + high) / 2.0 : finding.Expected;
            most = ShareOf(sensor, finding.Now, normal);
        }

        foreach (var also in finding.Also)
        {
            if (also.IsComparable)
            {
                most = Math.Max(most, ShareOf(Plants.Of(also.Gauge), also.Now, also.Normal));
            }
        }

        return most;
    }

    private static double ShareOf(Sensor sensor, double now, double normal)
    {
        var limit = now >= normal ? sensor.AlarmHigh : sensor.AlarmLow;
        return limit == null || double.IsNaN(now) || Math.Abs(limit.Value - normal) < 1e-9 ? 0 : (now - normal) / (limit.Value - normal);
    }

    private void End(Finding finding, Ending ending, int second, string by = "")
    {
        if (!finding.IsOpen)
        {
            return;
        }

        finding.End = ending;
        finding.EndAt = second;
        finding.LookBy = null;
        Write(new Entry(second, finding.Line, Happened.Ended, By: by, Ending: ending, Lasted: second - finding.At), finding);
    }

    private void Write(Entry entry, Finding? finding = null) =>
        _log.Add(finding == null ? entry : entry with
        {
            Finding = finding.Id,
            Gauge = entry.Gauge ?? finding.Gauge,
            Method = finding.Method,
            Now = finding.Method == Method.Twin ? finding.Gap : finding.Now,
            Change = finding.IsHeld ? Math.Sign(finding.LastPercent) : finding.Change,
            Percent = finding.IsHeld ? finding.LastPercent : finding.Percent,
            Spreads = double.IsNaN(finding.Spreads) ? 0 : finding.Spreads,
        });

    private void Hear(FeedNote note, int second)
    {
        var line = _lines[note.Line];
        var sentinel = _sentinels[note.Line];
        var wasStopped = line.IsStopped;

        switch (note.What)
        {
            case Told.Slowed:
                line.IsSlowed = true;

                // Nothing is found in the change itself: the detectors forget at once, and not only when they see the speed move
                sentinel.Relearn(Sentinel.SettleSeconds);
                return;
            case Told.FullSpeed:
                line.IsSlowed = false;
                sentinel.Relearn(Sentinel.SettleSeconds);
                return;
            case Told.LookingNow:
                line.LookUntil = second + SimFeed.LookSeconds;
                return;
            case Told.Stopped:
                line.IsStopped = true;
                line.IsStoppedByReadings = false;
                line.StoppedUntil = second + SimFeed.RepairSeconds;
                sentinel.Relearn(Sentinel.MendSettleSeconds);
                return;
            case Told.Tripped:
                line.IsStopped = line.IsTripped = true;
                line.IsStoppedByReadings = false;
                line.StoppedUntil = second + SimFeed.RepairSeconds;
                LookIsOver(note.Line);
                var open = _findings.Where(f => f.IsOpen && f.Line == note.Line && f.Method != Method.FlatLine).ToList();

                // The log reads in the order things happened: the reading reached its limit, the line tripped, the finding ended
                foreach (var finding in open)
                {
                    if (note.Sensor is { } sensor && (Plants.Of(sensor).Part == finding.Part || finding.Gauge == sensor || finding.Also.Any(a => a.Gauge == sensor)))
                    {
                        // The plant says which reading tripped the line, and that is the one the alarm names
                        var tripped = Plants.Of(sensor);
                        var at = sentinel.Now(sensor);
                        var limit = tripped.AlarmHigh is { } high && (tripped.AlarmLow is not { } low || Math.Abs(at - high) <= Math.Abs(at - low)) ? high : tripped.AlarmLow ?? tripped.AlarmHigh ?? 0;

                        if (finding.Stage != Stage.Alarm)
                        {
                            // The plant's own protection is a quarter of a second quicker than the mean of a second
                            Measure(finding);
                            AtItsLimit(finding, sensor, limit, second);
                        }
                        else
                        {
                            finding.AtLimit = sensor;
                            finding.LimitReached = limit;
                        }
                    }
                }

                Write(new Entry(second, note.Line, Happened.Plant, Gauge: note.Sensor, Told: Told.Tripped));

                foreach (var finding in open)
                {
                    // What else was open on the line ends because the line stands, not because it reached a limit
                    End(finding, finding.Stage == Stage.Alarm ? Ending.Tripped : Ending.Stopped, second);
                }

                sentinel.Relearn(Sentinel.MendSettleSeconds);
                return;
            case Told.Restarted:
                line.IsStopped = line.IsTripped = line.IsSlowed = line.IsStoppedByReadings = false;
                line.StoppedUntil = -1;
                _idle[note.Line] = 0;

                // What is normal is learnt again once the line has warmed up: nothing is read into its start
                sentinel.Relearn(Sentinel.MendSettleSeconds);
                break;
            case Told.BearingWorn or Told.FoundNothing:
                LookIsOver(note.Line);
                break;
            case Told.FilterChanged or Told.FittingTightened or Told.ProbeReplaced or Told.SensorReplaced or Told.BearingReplaced:
                if (note.What != Told.BearingReplaced)
                {
                    LookIsOver(note.Line);
                }

                foreach (var finding in _findings.Where(f => f.IsOpen && f.Line == note.Line))
                {
                    finding.IsMended |= note.Sensor is { } mended && (finding.Method == Method.FlatLine ? finding.Gauge == mended : Plants.Of(mended).Part == finding.Part);
                }

                // The readings now come back, which takes a while and is no new finding. A dead sensor that was changed is the one exception:
                // only its own readings change, and its detectors start anew by themselves when it moves again
                if (note.What != Told.SensorReplaced)
                {
                    sentinel.Relearn(Sentinel.MendSettleSeconds);
                }

                break;
        }

        Write(new Entry(second, note.Line, Happened.Plant, Gauge: note.Sensor, Told: note.What, DuringStop: wasStopped));
    }

    /// <summary>Why something can't be done now, or null. The same check runs when it is done.</summary>
    public string? WhyNot(Act act, int line, int findingId = 0)
    {
        if (IsOver)
        {
            return "The shift is over.";
        }

        if (line < 0 || line >= Plants.Lines)
        {
            return "There is no such line.";
        }

        var state = _lines[line];
        var finding = _findings.FirstOrDefault(f => f.Id == findingId);

        if (act is Act.Slow or Act.FullSpeed or Act.Stop && !_feed.TakesOrders)
        {
            return "These readings are not from a plant that the wall can act on, so a line can't be slowed or stopped here.";
        }

        switch (act)
        {
            case Act.Acknowledge:
                return finding is not { IsOpen: true } ? "That finding is over." : finding.AckBy != null ? "Somebody has already taken that finding." : null;
            case Act.Looking or Act.SendToLook:
                return state.IsStopped ? "The line is stopped." : state.LookUntil > Second ? "Somebody is already looking at this line." : null;
            case Act.Slow:
                return state.IsStopped ? "The line is stopped." : state.IsSlowed ? "The line is slowed already." : null;
            case Act.FullSpeed:
                return state.IsStopped ? "The line is stopped." : !state.IsSlowed ? "The line runs at full speed." : null;
            default:
                return state.IsStopped ? "The line is stopped already." : null;
        }
    }

    /// <summary>Does what a person asked for, if it can be done.</summary>
    /// <returns>Whether it was done.</returns>
    public bool Take(Taken taken)
    {
        if (WhyNot(taken.Act, taken.Line, taken.Finding) != null)
        {
            return false;
        }

        var second = Second;
        var state = _lines[taken.Line];

        switch (taken.Act)
        {
            case Act.Acknowledge:
                var finding = _findings.First(f => f.Id == taken.Finding);
                finding.AckBy = taken.By;
                Write(new Entry(second, taken.Line, Happened.Acknowledged, By: taken.By), finding);
                break;
            case Act.Looking or Act.SendToLook:
                // Marked here and not when the feed says so, so that a second press in the same quarter of a second is refused
                state.LookUntil = second + SimFeed.LookSeconds;
                _feed.Order(new Order(taken.Line, Deed.Look));
                var looked = _findings.Where(f => f.IsOpen && f.Line == taken.Line).ToList();

                foreach (var open in looked)
                {
                    open.LookBy = taken.By;
                    open.IsSent = taken.Act == Act.SendToLook;
                    open.WasLooked = true;
                    open.AckBy ??= taken.By;
                }

                _log.Add(new Entry(second, taken.Line, taken.Act == Act.Looking ? Happened.Looking : Happened.SentToLook, looked.FirstOrDefault()?.Id ?? 0, looked.FirstOrDefault()?.Gauge, taken.By));
                break;
            case Act.Slow:
                state.IsSlowed = true;
                _feed.Order(new Order(taken.Line, Deed.Slow));
                _log.Add(new Entry(second, taken.Line, Happened.Did, By: taken.By, Deed: Deed.Slow));
                break;
            case Act.FullSpeed:
                state.IsSlowed = false;
                _feed.Order(new Order(taken.Line, Deed.FullSpeed));
                _log.Add(new Entry(second, taken.Line, Happened.Did, By: taken.By, Deed: Deed.FullSpeed));
                break;
            case Act.Stop:
                state.IsStopped = true;
                state.IsStoppedByReadings = false;
                LookIsOver(taken.Line);
                _feed.Order(new Order(taken.Line, Deed.Stop));
                _log.Add(new Entry(second, taken.Line, Happened.Did, By: taken.By, Deed: Deed.Stop));

                foreach (var open in _findings.Where(f => f.IsOpen && f.Line == taken.Line && f.Method != Method.FlatLine).ToList())
                {
                    End(open, Ending.Stopped, second, taken.By);
                }

                break;
        }

        return true;
    }

    /// <summary>The shift is over: what is still open is handed over. A feed that ended by itself (a recording) is closed the same way, so its open findings get their last line too.</summary>
    public void Close()
    {
        if (_isClosed)
        {
            return;
        }

        _isClosed = true;
        IsOver = true;

        foreach (var finding in _findings.Where(f => f.IsOpen).ToList())
        {
            End(finding, Ending.Handover, Second);
        }
    }

    /// <summary>Somebody deleted their data: what they did stays in the log, and that they did it does not.</summary>
    public void Forget(string userId)
    {
        for (var i = 0; i < _log.Count; i++)
        {
            if (_log[i].By == userId)
            {
                _log[i] = _log[i] with { By = "" };
            }
        }

        foreach (var finding in _findings)
        {
            finding.AckBy = finding.AckBy == userId ? "" : finding.AckBy;
            finding.LookBy = finding.LookBy == userId ? "" : finding.LookBy;
        }
    }
}

/// <summary>Opening a plant: its shift is played to where it stood, from its feed and from what was pressed in it.</summary>
public static class Shifts
{
    /// <summary>
    /// Makes the watch of a shift and plays it to a tick. The same feed, and the same things pressed before the same ticks in the same order, give the same readings and the same log.
    /// A feed without a past is not played: its watch starts where the shift stood, knows nothing of what was pressed before, and learns what is normal from the readings that come.
    /// </summary>
    /// <param name="firstTick">What the feed's first reading is counted as.</param>
    /// <param name="toTick">Where the shift stood. A new shift is played through its pre-roll, so its charts are full and its detectors have learnt.</param>
    /// <param name="lastTick">The shift's last tick, which it is never played past.</param>
    /// <param name="onRow">Gets each row of readings that was played, oldest first.</param>
    public static Watch Open(IFeed feed, int firstTick, int toTick, IReadOnlyList<Taken> taken, int lastTick, ReadingsOf? onRow = null)
    {
        if (!feed.HasPast)
        {
            return new Watch(feed, Math.Min(Math.Max(toTick, Schedule.PreRollTicks), lastTick));
        }

        var watch = new Watch(feed, firstTick);
        var target = Math.Max(toTick, Schedule.PreRollTicks);
        target = Math.Max(target, taken.Count == 0 ? 0 : taken.Max(t => t.Tick) + 1);
        target = Math.Min(target, lastTick);
        Span<float> row = stackalloc float[Plants.Lines * Plants.PerLine];
        var next = 0;

        while (watch.Tick < target)
        {
            while (next < taken.Count && taken[next].Tick <= watch.Tick)
            {
                watch.Take(taken[next++]);
            }

            if (!watch.Step(row))
            {
                break;
            }

            onRow?.Invoke(row);
        }

        // What was found before now was said then, or nobody was there to hear it
        watch.TakeNews();
        return watch;
    }

    /// <summary>What was pressed in a shift, in the order it is played again in: by tick, and within a tick in the order it was pressed.</summary>
    public static List<Taken> InOrder(IEnumerable<Taken> taken) => [.. taken.OrderBy(t => t.Tick).ThenBy(t => t.Order)];
}

public delegate void ReadingsOf(ReadOnlySpan<float> row);
