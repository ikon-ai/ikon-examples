/// <summary>
/// The last readings of one thing, and of a second thing it is compared with, one a second. It keeps a base window (what is normal) and, after it, a short window (what is happening now),
/// with the sums that a straight-line fit needs, so a new second costs the same however long the windows are.
/// </summary>
public sealed class Window
{
    private readonly int _base;
    private readonly int _gap;
    private readonly int _short;
    private readonly double[] _xs;
    private readonly double[] _ys;
    private int _head;
    private int _pushes;
    private double _sx, _sy, _sxx, _sxy, _syy, _shortX, _shortY;

    /// <param name="baseSeconds">How long the base window is.</param>
    /// <param name="shortSeconds">How long the short window is, which ends now. With 0 there is only the base window, which then ends now.</param>
    /// <param name="gapSeconds">How long ago the base window ended when the short one began. Something that develops slowly would otherwise become normal before it is noticed.</param>
    public Window(int baseSeconds, int shortSeconds, int gapSeconds = 0)
    {
        _base = baseSeconds;
        _short = shortSeconds;
        _gap = gapSeconds;
        _xs = new double[baseSeconds + gapSeconds + shortSeconds];
        _ys = new double[_xs.Length];
    }

    public int Count { get; private set; }

    public bool IsFull => Count >= _xs.Length;

    public void Reset()
    {
        Count = 0;
        _head = 0;
        _pushes = 0;
        _sx = _sy = _sxx = _sxy = _syy = _shortX = _shortY = 0;
    }

    public void Push(double x, double y)
    {
        var size = _xs.Length;

        if (Count == size)
        {
            // The oldest leaves the base window
            Add(_xs[_head], _ys[_head], -1);
        }
        else
        {
            Count++;
        }

        _xs[_head] = x;
        _ys[_head] = y;
        _head = (_head + 1) % size;

        if (_short > 0)
        {
            _shortX += x;
            _shortY += y;

            if (Count > _short)
            {
                // The one that is now older than the short window leaves it
                var left = (_head - 1 - _short + 2 * size) % size;
                _shortX -= _xs[left];
                _shortY -= _ys[left];
            }
        }

        if (Count > _short + _gap)
        {
            // And the one that is now older than the gap is part of what is normal
            var entered = (_head - 1 - _short - _gap + 2 * size) % size;
            Add(_xs[entered], _ys[entered], 1);
        }

        // Sums that are added to and taken from for hours drift, so they are made anew now and then
        if (++_pushes >= 512)
        {
            Recount();
        }
    }

    private void Add(double x, double y, int sign)
    {
        _sx += sign * x;
        _sy += sign * y;
        _sxx += sign * x * x;
        _sxy += sign * x * y;
        _syy += sign * y * y;
    }

    private void Recount()
    {
        _pushes = 0;
        _sx = _sy = _sxx = _sxy = _syy = _shortX = _shortY = 0;
        var size = _xs.Length;

        for (var i = 0; i < Count; i++)
        {
            // i counts back from the newest
            var at = (_head - 1 - i + 2 * size) % size;

            if (i < _short)
            {
                _shortX += _xs[at];
                _shortY += _ys[at];
            }
            else if (i >= _short + _gap)
            {
                Add(_xs[at], _ys[at], 1);
            }
        }
    }

    private int InBase => Math.Max(0, Count - _short - _gap);

    /// <summary>Whether enough has been seen to say what is normal at all.</summary>
    public bool HasBase => InBase >= 5;

    private int InShort => Math.Min(Count, _short);

    public double BaseX => InBase == 0 ? 0 : _sx / InBase;

    public double BaseY => InBase == 0 ? 0 : _sy / InBase;

    public double ShortX => InShort == 0 ? BaseX : _shortX / InShort;

    public double ShortY => InShort == 0 ? BaseY : _shortY / InShort;

    /// <summary>How much y changes for one more of x in the base window, by least squares. 0 when x hardly moved.</summary>
    public double Slope
    {
        get
        {
            var n = InBase;

            if (n < 3)
            {
                return 0;
            }

            var spreadX = _sxx - _sx * _sx / n;
            return spreadX < 1e-6 * n ? 0 : (_sxy - _sx * _sy / n) / spreadX;
        }
    }

    public double SpreadX => InBase < 3 ? 0 : Math.Max(0, _sxx - _sx * _sx / InBase);

    /// <summary>How far the base window's readings scatter around the fitted line (around their mean, when x hardly moved).</summary>
    public double Scatter
    {
        get
        {
            var n = InBase;

            if (n < 3)
            {
                return 0;
            }

            var slope = Slope;
            var left = _syy - _sy * _sy / n - slope * (_sxy - _sx * _sy / n);
            return Math.Sqrt(Math.Max(0, left) / (n - 2));
        }
    }

    /// <summary>What the base window's line says y is at an x.</summary>
    public double Expected(double x) => BaseY + Slope * (x - BaseX);
}

/// <summary>Something a detector found before any alarm limit was reached.</summary>
/// <param name="From">The first second of the stretch of readings that triggered it. For <see cref="Method.Rate"/>: the second that <paramref name="Normal"/> is of.</param>
/// <param name="At">The second at which it triggered.</param>
/// <param name="Normal">What the reading normally is: the base window's level, or what line speed says it should be. For <see cref="Method.FlatLine"/>: the value the sensor stands at.</param>
/// <param name="Scatter">How much one reading normally scatters around that.</param>
/// <param name="Slope">For <see cref="Method.Relation"/>: how much the reading normally changes for one more of line speed. For <see cref="Method.Rate"/>: how fast it moves, a second.</param>
/// <param name="AtSpeed">The line speed that <paramref name="Normal"/> is for.</param>
/// <param name="Sigmas">How many of its normal spreads the measure is out by.</param>
/// <param name="BaseSpeed">For <see cref="Method.Relation"/>: the mean of the line speeds that the relation was fitted on.</param>
/// <param name="SpreadSpeed">For <see cref="Method.Relation"/>: how far those speeds were spread, as a sum of squares.</param>
public readonly record struct Signal(Gauge Gauge, Method Method, int From, int At, double Normal, double Scatter, double Slope, double AtSpeed, double Sigmas, double BaseSpeed = 0, double SpreadSpeed = 0);

/// <summary>What a line's sensors read while it ran steadily at one speed with nothing wrong on it: what is normal in that operating state.</summary>
/// <param name="Speed">The line speed of the state. 1 for a line without a speed sensor.</param>
/// <param name="Mean">Each sensor's level, at the index of its <see cref="Gauge"/>. NaN for a sensor that has no readings.</param>
/// <param name="Scatter">How much one reading of each sensor scatters around its level.</param>
/// <param name="Slope">For a sensor that follows line speed: how much it changes for one more of line speed.</param>
public sealed record Baseline(double Speed, double[] Mean, double[] Scatter, double[] Slope);

/// <summary>
/// The detectors of one line. Give it one sample of readings at a time: a second's mean, or one reading of a feed whose readings are further apart.
/// Everything here is arithmetic on the readings: no model has a say in what is found.
/// </summary>
public sealed class Sentinel
{
    /// <summary>What is normal is learnt from this many samples.</summary>
    public const int BaseSeconds = 90;

    /// <summary>What is normal ended this many samples before what is happening now began.</summary>
    public const int GapSeconds = 30;

    /// <summary>What is happening now is the mean of this many samples.</summary>
    public const int ShortSeconds = 10;

    /// <summary>How fast a reading moves is measured over this many samples.</summary>
    public const int RateSeconds = 60;

    /// <summary>A sensor that repeats one value for this many samples has died, unless it has been seen to repeat values for a quarter as long while it lived.</summary>
    public const int FlatSeconds = 10;

    /// <summary>A sensor is not called dead before it has given this many samples, in which the detectors see how long it normally repeats a value.</summary>
    public const int FlatLearn = 30;

    /// <summary>
    /// Nor before its value has been seen to change this many times. A sensor that has shown one value since its first reading (a small reading written with one decimal) can't be told
    /// from a dead one, and is not called dead.
    /// </summary>
    public const int FlatChanges = 10;

    /// <summary>How many samples the detectors need before they know what is normal.</summary>
    public const int LearnSeconds = BaseSeconds + GapSeconds + ShortSeconds;

    /// <summary>A measure this many of its spreads out is unusual, and the stretch of readings that triggered a finding starts there.</summary>
    public const double Band = 3;

    /// <summary>A measure this many of its spreads out, for <see cref="Sustain"/> samples in a row, is a finding.</summary>
    public const double Trigger = 6;

    public const int Sustain = 5;

    /// <summary>After line speed has changed, the detectors wait this many samples before they learn what is normal again.</summary>
    public const int SettleSeconds = 30;

    /// <summary>After a line stood, or a part of it was mended, they wait this many: temperatures take longer to come back than speed does.</summary>
    public const int MendSettleSeconds = 60;

    /// <summary>Two line speeds that differ by less than this share are the same operating state.</summary>
    public const double StateStep = 0.04;

    // Line speed wanders by a percent or two with the parts that come. A change of this share of it is a change of speed
    private const double SpeedStep = 0.08;

    // After this many samples without any reading, what was normal before is not trusted any more
    private const int LongGap = 10;

    private const int MostStates = 8;

    // The mean of the short window scatters less than one sample does, but not by the full square root, because neighbouring samples are alike
    private static readonly double ShortSpread = 1.5 / Math.Sqrt(ShortSeconds);

    private readonly int _pace;
    private readonly Window[] _level = new Window[Plants.PerLine];
    private readonly Window[] _rate = new Window[Plants.PerLine];
    private readonly Window _twin = new(BaseSeconds, ShortSeconds, GapSeconds);
    private readonly int[] _out = new int[Plants.PerLine];
    private readonly int[] _beyond = new int[Plants.PerLine];
    private readonly int[] _run = new int[Plants.PerLine];
    private readonly int[] _longest = new int[Plants.PerLine];
    private readonly int[] _seen = new int[Plants.PerLine];
    private readonly int[] _changes = new int[Plants.PerLine];
    private readonly bool[] _isDead = new bool[Plants.PerLine];
    private readonly bool[] _isMoving = new bool[Plants.PerLine];
    private readonly float[] _last = new float[Plants.PerLine];
    private readonly List<Baseline> _known = [];
    private int _twinOut;
    private int _twinBeyond;
    private int _settle;
    private int _learnt;
    private int _missing;

    /// <param name="pace">How many seconds one sample stands for. See <see cref="IFeed.Pace"/>.</param>
    public Sentinel(int pace = 1)
    {
        _pace = Math.Max(1, pace);

        for (var g = 0; g < Plants.PerLine; g++)
        {
            _level[g] = new Window(BaseSeconds, ShortSeconds, GapSeconds);
            _rate[g] = new Window(RateSeconds, 0);
        }
    }

    /// <summary>Whether the line has run at one speed for long enough that the detectors know what is normal.</summary>
    public bool IsSteady => _settle == 0 && _learnt >= LearnSeconds;

    /// <summary>Whether the readings are past the change of speed, the stop or the repair that made the detectors forget. What is normal may still be being learnt.</summary>
    public bool IsSettled => _settle == 0;

    public bool IsRunning { get; private set; } = true;

    /// <summary>Whether a sensor has given any reading at all. A recording may lack sensors.</summary>
    public bool Has(Gauge gauge) => _seen[(int)gauge] > 0;

    /// <summary>The mean of the last samples of a sensor, or NaN when it has none.</summary>
    public double Now(Gauge gauge) => _level[(int)gauge].Count == 0 ? double.NaN : _level[(int)gauge].ShortY;

    /// <summary>How fast a sensor's reading moves, a second, over the last minute of samples or what there is of it.</summary>
    public double RateOf(Gauge gauge) => _rate[(int)gauge].Count < 15 ? 0 : _rate[(int)gauge].Slope;

    /// <summary>Whether a sensor's last reading differs from the one before, which a dead sensor's never does.</summary>
    public bool IsMoving(Gauge gauge) => _isMoving[(int)gauge];

    /// <summary>What was normal when the line last ran steadily at this speed with nothing wrong, or null when it never did.</summary>
    public Baseline? KnownAt(double speed) => _known.FirstOrDefault(b => Math.Abs(b.Speed - speed) <= StateStep * Math.Max(1, Math.Abs(speed)));

    /// <summary>The detectors forget what was normal and learn it again, after waiting for the readings to settle. Nothing is found meanwhile.</summary>
    public void Relearn(int settle)
    {
        Forget();
        _settle = Math.Max(_settle, settle);
    }

    /// <param name="means">Each sensor's mean over the sample. NaN for a sensor without a reading in it.</param>
    /// <param name="isStill">For each sensor, whether every reading of the sample was the same value.</param>
    /// <param name="second">The second at which the sample ends.</param>
    /// <param name="signals">Gets what was found in this sample.</param>
    /// <param name="isClean">Nothing is known to be wrong on the line, so what the detectors have learnt may be kept as the normal of this operating state.</param>
    public void Sample(ReadOnlySpan<float> means, ReadOnlySpan<bool> isStill, int second, List<Signal> signals, bool isClean = false)
    {
        var hasAny = false;

        for (var g = 0; g < Plants.PerLine; g++)
        {
            hasAny |= !float.IsNaN(means[g]);
        }

        if (!hasAny)
        {
            // A gap in the readings is a gap. Nothing is read into it, and after a long one the detectors learn again
            _missing++;
            return;
        }

        if (_missing >= LongGap)
        {
            Forget();
        }

        _missing = 0;

        // A recording may lack sensors, which then read NaN and are left alone. Without a speed sensor the line is taken to run steadily
        var hasSpeed = !float.IsNaN(means[(int)Gauge.Speed]) || Has(Gauge.Speed);
        var speed = !float.IsNaN(means[(int)Gauge.Speed]) ? means[(int)Gauge.Speed] : Has(Gauge.Speed) ? _last[(int)Gauge.Speed] : 1f;
        IsRunning = !hasSpeed || speed > 0.1 * Plants.Of(Gauge.Speed).High;

        for (var g = 0; g < Plants.PerLine; g++)
        {
            if (float.IsNaN(means[g]))
            {
                continue;
            }

            var isSame = isStill[g] && _seen[g] > 0 && means[g] == _last[g];
            _isMoving[g] = !isSame;

            if (isSame)
            {
                // A line that stands reads the same zero again and again, and so does a reading at the bottom of its range. Neither is a dead sensor
                if (IsRunning && means[g] > Plants.Sensors[g].Low)
                {
                    _run[g]++;
                }
            }
            else
            {
                if (_isDead[g])
                {
                    // It lives again: a new sensor, whose readings are not held to what the old one stood at
                    Reset(g);
                }
                else
                {
                    // A coarse sensor repeats a value for a while without having died. How long is learnt here
                    _longest[g] = Math.Max(_longest[g], _run[g]);
                }

                _run[g] = 0;
                _isDead[g] = false;
                _changes[g] += _seen[g] > 0 ? 1 : 0;
            }

            _last[g] = means[g];
            _seen[g]++;

            if (!_isDead[g] && _seen[g] >= FlatLearn && _changes[g] >= FlatChanges && _run[g] >= Math.Max(FlatSeconds, 4 * _longest[g]))
            {
                _isDead[g] = true;
                signals.Add(new Signal((Gauge)g, Method.FlatLine, second - _run[g] * _pace, second, means[g], 0, 0, speed, 0));
            }
        }

        var speeds = _level[(int)Gauge.Speed];
        var hasMoved = hasSpeed && speeds.HasBase && Math.Abs(speeds.ShortY - speeds.BaseY) > SpeedStep * Math.Max(Math.Abs(speeds.BaseY), 1);

        if (!IsRunning)
        {
            // The line stands: what was normal is not normal any more, and when it runs again it takes a while to come back
            Forget();
            _settle = MendSettleSeconds;
        }
        else if (hasMoved)
        {
            Forget();
            _settle = Math.Max(_settle, SettleSeconds);
        }
        else if (_settle > 0 && --_settle == 0)
        {
            Forget();
        }

        // Also while the line settles, so that an open finding can still be followed
        for (var g = 0; g < Plants.PerLine; g++)
        {
            if (!float.IsNaN(means[g]))
            {
                _level[g].Push(speed, means[g]);
                _rate[g].Push(second, means[g]);
            }
        }

        if (_settle > 0)
        {
            return;
        }

        _learnt++;
        var gap = means[(int)Gauge.DryerA] - means[(int)Gauge.DryerB];

        if (!float.IsNaN(gap))
        {
            _twin.Push(0, gap);
        }

        for (var g = 0; g < Plants.PerLine; g++)
        {
            var sensor = Plants.Sensors[g];

            if (float.IsNaN(means[g]))
            {
                continue;
            }

            // A sensor that stands still is a finding of its own, and nothing else is read into the value it stopped at
            if (!_level[g].IsFull || _run[g] >= Quiet(g) || sensor.Twin is { } other && _run[(int)other] >= Quiet((int)other))
            {
                _out[g] = _beyond[g] = 0;
                continue;
            }

            switch (sensor.Watch)
            {
                case Method.Relation:
                case Method.Baseline:
                    Level(sensor, second, signals);
                    break;
                case Method.Rate:
                    Rate(sensor, second, signals);
                    break;
                case Method.Twin when sensor.Twin > sensor.Gauge && _twin.IsFull:
                    Twin(sensor, second, signals);
                    break;
            }
        }

        if (isClean && IsSteady && _twinOut == 0 && Array.TrueForAll(_out, o => o == 0))
        {
            Remember(hasSpeed ? speeds.BaseY : 1);
        }
    }

    // How long a sensor may repeat a value before the other detectors leave it alone
    private int Quiet(int g) => Math.Max(3, 2 * _longest[g]);

    private void Forget()
    {
        for (var g = 0; g < Plants.PerLine; g++)
        {
            _level[g].Reset();
            _rate[g].Reset();
            _out[g] = _beyond[g] = 0;
        }

        _twin.Reset();
        _twinOut = _twinBeyond = _learnt = 0;
    }

    /// <summary>One sensor's detectors start anew, and with them the pair's when it has a twin.</summary>
    private void Reset(int g)
    {
        _level[g].Reset();
        _rate[g].Reset();
        _out[g] = _beyond[g] = 0;

        if (Plants.Sensors[g].Twin != null)
        {
            _twin.Reset();
            _twinOut = _twinBeyond = 0;
        }
    }

    /// <summary>Keeps what the detectors have learnt as the normal of this operating state, in place of what was kept for the same speed before.</summary>
    private void Remember(double speed)
    {
        var mean = new double[Plants.PerLine];
        var scatter = new double[Plants.PerLine];
        var slope = new double[Plants.PerLine];

        for (var g = 0; g < Plants.PerLine; g++)
        {
            var sensor = Plants.Sensors[g];
            var window = _level[g];
            var isRelation = sensor.Watch == Method.Relation;
            mean[g] = window.IsFull ? isRelation ? window.Expected(speed) : window.BaseY : double.NaN;
            scatter[g] = Math.Max(isRelation ? window.Scatter : Spread(window), Floor(sensor));
            slope[g] = isRelation ? window.Slope : 0;
        }

        _known.RemoveAll(b => Math.Abs(b.Speed - speed) <= StateStep * Math.Max(1, Math.Abs(speed)));

        if (_known.Count >= MostStates)
        {
            _known.RemoveAt(0);
        }

        _known.Add(new Baseline(speed, mean, scatter, slope));
    }

    /// <summary>The smallest scatter a sensor is taken to have, so that a recording with coarse steps does not make every step a finding.</summary>
    public static double Floor(Sensor sensor) => (sensor.High - sensor.Low) * 0.0005;

    /// <summary>A reading against its own recent level, or against what line speed says it should be.</summary>
    private void Level(Sensor sensor, int second, List<Signal> signals)
    {
        var g = (int)sensor.Gauge;
        var window = _level[g];
        var isRelation = sensor.Watch == Method.Relation;

        // Without the relation, x is left out of it: the fit is then the mean
        var expected = isRelation ? window.Expected(window.ShortX) : window.BaseY;
        var scatter = Math.Max(isRelation ? window.Scatter : Spread(window), Floor(sensor));

        // A line fitted to speeds that hardly differed says little about another speed. The further the speed now is from those it was fitted on,
        // the wider the reading may be off it: the prediction interval of a straight-line fit
        var away = window.ShortX - window.BaseX;
        var reach = isRelation ? away * away / Math.Max(window.SpreadX, 1e-9) : 0;
        var sigmas = (window.ShortY - expected) / (scatter * Math.Sqrt(ShortSpread * ShortSpread + reach));

        if (Count(ref _out[g], ref _beyond[g], sigmas))
        {
            signals.Add(new Signal(sensor.Gauge, sensor.Watch, second - (_out[g] + ShortSeconds / 2) * _pace, second, expected, scatter, isRelation ? window.Slope : 0, window.ShortX, sigmas, window.BaseX, isRelation ? window.SpreadX : 0));
        }
    }

    private static double Spread(Window window)
    {
        // Around the mean, not around a line through line speed
        var slope = window.Slope;
        return Math.Sqrt(window.Scatter * window.Scatter + slope * slope * window.SpreadX / Math.Max(1, BaseSeconds - 2));
    }

    /// <summary>How fast a reading moves, against how well a straight line through the last minute of samples can be told from no movement at all.</summary>
    private void Rate(Sensor sensor, int second, List<Signal> signals)
    {
        var g = (int)sensor.Gauge;
        var window = _rate[g];

        if (!window.IsFull)
        {
            return;
        }

        var slope = window.Slope;
        var scatter = Math.Max(window.Scatter, Floor(sensor));
        var sigmas = slope / (scatter / Math.Sqrt(Math.Max(window.SpreadX, 1)));

        // Only towards an alarm limit: a pressure that recovers is no finding
        var isTowardsLimit = slope > 0 ? sensor.AlarmHigh != null : sensor.AlarmLow != null;

        if (Count(ref _out[g], ref _beyond[g], isTowardsLimit ? sigmas : 0))
        {
            // The level it is compared with is the fitted line's at the window's first sample, so the finding's stretch of time begins there too
            var first = second - (RateSeconds - 1) * _pace;
            signals.Add(new Signal(sensor.Gauge, Method.Rate, first, second, window.Expected(first), scatter, slope, _level[(int)Gauge.Speed].ShortY, sigmas));
        }
    }

    /// <summary>Two sensors that measure the same thing, against the gap they normally have.</summary>
    private void Twin(Sensor sensor, int second, List<Signal> signals)
    {
        var scatter = Math.Max(Spread(_twin), Floor(sensor));
        var sigmas = (_twin.ShortY - _twin.BaseY) / (scatter * ShortSpread);

        if (Count(ref _twinOut, ref _twinBeyond, sigmas))
        {
            // The one of the two that has left its own level is the one to look at. Which of them is wrong the readings can't say
            var a = _level[(int)sensor.Gauge];
            var b = _level[(int)sensor.Twin!.Value];
            var moved = Math.Abs(a.ShortY - a.BaseY) >= Math.Abs(b.ShortY - b.BaseY) ? sensor.Gauge : sensor.Twin.Value;
            signals.Add(new Signal(moved, Method.Twin, second - (_twinOut + ShortSeconds / 2) * _pace, second, _twin.BaseY, scatter, 0, _level[(int)Gauge.Speed].ShortY, sigmas));
        }
    }

    /// <summary>Counts how long a measure has been out of its band and past the trigger.</summary>
    /// <returns>True in the sample in which it has been past the trigger for long enough.</returns>
    private static bool Count(ref int outFor, ref int beyondFor, double sigmas)
    {
        var size = Math.Abs(sigmas);
        outFor = size >= Band ? outFor + 1 : 0;
        beyondFor = size >= Trigger ? beyondFor + 1 : 0;
        return beyondFor == Sustain;
    }

    /// <summary>How far out a measure is, as a word for the page: "clear" from the trigger on, "very clear" from twice the trigger.</summary>
    /// <remarks>It says how far the reading is from what is normal, in the sensor's own normal spread. It is no probability that the finding is real.</remarks>
    public static string Clarity(double spreads) => double.IsNaN(spreads) ? "" : Math.Abs(spreads) >= 2 * Trigger ? "very clear" : Math.Abs(spreads) >= Trigger ? "clear" : "faint";
}
