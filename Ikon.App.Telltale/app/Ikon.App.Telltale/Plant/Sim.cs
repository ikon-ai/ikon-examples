/// <summary>What goes wrong in the simulated plant.</summary>
public enum Trouble
{
    /// <summary>A spindle bearing wears: vibration, bearing temperature and motor power climb while speed does not.</summary>
    BearingWear,

    /// <summary>Dryer probe A reads higher and higher. The dryer is controlled on it, so the real temperature, and probe B, fall.</summary>
    SensorDrift,

    /// <summary>The coolant filter clogs: the pressure drop over it rises and the flow falls.</summary>
    FilterClog,

    /// <summary>The hydraulics lose oil at a fitting: the pressure sinks slowly.</summary>
    SlowLeak,

    /// <summary>A sensor dies and repeats its last reading.</summary>
    DeadSensor,
}

/// <param name="Onset">The tick at which it begins.</param>
/// <param name="Dead">For <see cref="Trouble.DeadSensor"/>: which sensor.</param>
public sealed record Fault(Trouble Trouble, int Line, int Onset, Gauge Dead = Gauge.CoolantTemp);

/// <summary>Which faults a shift has and when they begin. The same seed and shift always give the same.</summary>
public static class Schedule
{
    /// <summary>The simulation runs this long before a shift's clock starts, so the largest chart is full and the detectors know what is normal.</summary>
    public const int PreRollSeconds = 360;

    public const int ShiftSeconds = 16 * 60;

    public const int PreRollTicks = PreRollSeconds * Plants.TicksPerSecond;

    /// <summary>A shift's last tick, counted from the start of the pre-roll.</summary>
    public const int LastTick = (PreRollSeconds + ShiftSeconds) * Plants.TicksPerSecond;

    private static readonly Gauge[] CanDie = [Gauge.CoolantTemp, Gauge.BearingRear, Gauge.CoolantFlow, Gauge.Rejects];

    public static IReadOnlyList<Fault> Of(ulong seed, int shift)
    {
        var dice = new Dice(seed * 0x9E3779B97F4A7C15UL + (ulong)shift * 0xD1B54A32D192ED03UL + 77);
        var kinds = new List<Trouble> { Trouble.BearingWear, Trouble.SlowLeak, Trouble.FilterClog, Trouble.SensorDrift, Trouble.DeadSensor };

        // A dead sensor is the least to look at, so it never opens a shift. A plant's first shift opens with a bearing, which shows the most
        for (var i = kinds.Count - 1; i > 0; i--)
        {
            var j = dice.Below(i + 1);
            (kinds[i], kinds[j]) = (kinds[j], kinds[i]);
        }

        var first = shift <= 1 ? kinds.IndexOf(Trouble.BearingWear) : kinds.FindIndex(k => k != Trouble.DeadSensor);
        (kinds[0], kinds[first]) = (kinds[first], kinds[0]);

        int[] lines = [0, 1, 2];

        for (var i = 2; i > 0; i--)
        {
            var j = dice.Below(i + 1);
            (lines[i], lines[j]) = (lines[j], lines[i]);
        }

        var faults = new List<Fault>();

        for (var i = 0; i < kinds.Count; i++)
        {
            // The first has begun just before anybody looks, so the first early warning comes within a minute
            var onset = i == 0 ? PreRollSeconds - 12 : PreRollSeconds + i * 180 - 10 + dice.Below(21);
            faults.Add(new Fault(kinds[i], lines[i % Plants.Lines], onset * Plants.TicksPerSecond, CanDie[dice.Below(CanDie.Length)]));
        }

        return faults;
    }
}

/// <summary>Numbers from a seed, the same on every machine: only whole-number arithmetic.</summary>
public struct Dice(ulong seed)
{
    private ulong _state = seed;

    public ulong Next()
    {
        var z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public int Below(int count) => (int)(Next() % (ulong)count);

    /// <summary>Roughly bell-shaped around 0 with a spread of 1: the sum of four dice. It never goes past 3.5, as real sensor noise rarely does either.</summary>
    public double Bell()
    {
        var bits = Next();
        var sum = (bits & 0xFFFF) + ((bits >> 16) & 0xFFFF) + ((bits >> 32) & 0xFFFF) + (bits >> 48);
        return (sum / 65536.0 - 2.0) * 1.7320508075688772;
    }
}

/// <summary>
/// The simulated plant: three lines that each turn a spindle, hold hydraulic pressure, pump coolant through a filter and dry parts, with the faults of a <see cref="Schedule"/> developing over minutes.
/// It uses only its seed and the orders it is given, so playing the same orders at the same ticks gives the same readings on any machine.
/// </summary>
public sealed class SimFeed : IFeed
{
    private const double Dt = 1.0 / Plants.TicksPerSecond;
    public const double FullSpeed = 60;
    public const double SlowFactor = 0.7;

    /// <summary>A line that stopped, by hand or by a trip, is repaired and starts again after this long.</summary>
    public const int RepairSeconds = 45;

    /// <summary>Somebody who is sent to look reports back after this long.</summary>
    public const int LookSeconds = 40;

    // Seconds from the first sign to the alarm limit when nobody does anything, roughly
    private const double WearSeconds = 380;
    private const double LeakSeconds = 400;
    private const double ClogSeconds = 420;
    private const double DriftSeconds = 400;

    private sealed class Line
    {
        public Dice Dice;
        public double Factor = 1;
        public double Wander;
        public double Speed = FullSpeed;
        public double BearingFront = 60;
        public double BearingRear = 55;
        public double CoolantTemp = 24;
        public double Dryer = 180;
        public double Rejects = 1.2;
        public int StoppedUntil = -1;
        public int LookDue = -1;
        public int Beyond;
        public readonly double[] Progress = new double[5];
        public readonly bool[] IsOn = new bool[5];
        public Gauge Dead;
        public float Frozen;

        // What was put right while the line stood, which the plant reports when it starts again
        public readonly List<FeedNote> Later = [];
    }

    private readonly Line[] _lines = new Line[Plants.Lines];
    private readonly IReadOnlyList<Fault> _faults;

    public SimFeed(ulong seed, IReadOnlyList<Fault> faults)
    {
        _faults = faults;

        for (var i = 0; i < _lines.Length; i++)
        {
            _lines[i] = new Line { Dice = new Dice(seed * 0x2545F4914F6CDD1DUL + (ulong)i * 0x9E3779B97F4A7C15UL + 1) };
        }
    }

    public int Tick { get; private set; }

    public bool TakesOrders => true;

    public string Kind => "Simulation";

    public IReadOnlyList<Fault> Faults => _faults;

    /// <summary>Whether a fault is developing on a line now. Only tests and measurements ask: the app never does.</summary>
    public bool IsDeveloping(int line, Trouble trouble) => _lines[line].IsOn[(int)trouble];

    public void Order(Order order)
    {
        if (order.Line < 0 || order.Line >= _lines.Length)
        {
            return;
        }

        var line = _lines[order.Line];
        var isStopped = line.StoppedUntil >= 0;

        switch (order.What)
        {
            case Deed.Slow when !isStopped && line.Factor > SlowFactor:
                line.Factor = SlowFactor;
                _pending.Add(new FeedNote(order.Line, Told.Slowed));
                break;
            case Deed.FullSpeed when !isStopped && line.Factor < 1:
                line.Factor = 1;
                _pending.Add(new FeedNote(order.Line, Told.FullSpeed));
                break;
            case Deed.Stop when !isStopped:
                Stand(order.Line, line);
                _pending.Add(new FeedNote(order.Line, Told.Stopped));
                break;
            case Deed.Look when line.LookDue < 0 && !isStopped:
                line.LookDue = Tick + LookSeconds * Plants.TicksPerSecond;
                _pending.Add(new FeedNote(order.Line, Told.LookingNow));
                break;
        }
    }

    private readonly List<FeedNote> _pending = [];
    private readonly float[] _last = new float[Plants.Lines * Plants.PerLine];

    public bool Step(Span<float> into, List<FeedNote> notes)
    {
        notes.AddRange(_pending);
        _pending.Clear();

        foreach (var fault in _faults)
        {
            if (fault.Onset == Tick)
            {
                Begin(fault);
            }
        }

        for (var i = 0; i < _lines.Length; i++)
        {
            StepLine(i, _lines[i], into.Slice(i * Plants.PerLine, Plants.PerLine), notes);
        }

        into[.._last.Length].CopyTo(_last);
        Tick++;
        return true;
    }

    private void Begin(Fault fault)
    {
        var line = _lines[fault.Line];

        // A fault that would begin on a stopped line has nothing to act on, and does not begin
        if (line.StoppedUntil >= 0 || line.IsOn[(int)fault.Trouble])
        {
            return;
        }

        line.IsOn[(int)fault.Trouble] = true;
        line.Progress[(int)fault.Trouble] = 0;

        if (fault.Trouble == Trouble.DeadSensor)
        {
            line.Dead = fault.Dead;
            line.Frozen = _last[Plants.Index(fault.Line, fault.Dead)];
        }
    }

    private void StepLine(int number, Line line, Span<float> into, List<FeedNote> notes)
    {
        if (line.StoppedUntil >= 0 && Tick >= line.StoppedUntil)
        {
            notes.AddRange(line.Later);
            line.Later.Clear();
            line.StoppedUntil = -1;
            line.LookDue = -1;
            line.Factor = 1;
            notes.Add(new FeedNote(number, Told.Restarted));
        }

        if (line.LookDue >= 0 && Tick >= line.LookDue)
        {
            line.LookDue = -1;

            if (!Mend(number, line, notes, alsoBearing: false))
            {
                // A bearing can't be changed while the spindle turns
                notes.Add(new FeedNote(number, line.IsOn[(int)Trouble.BearingWear] ? Told.BearingWorn : Told.FoundNothing));
            }
        }

        ref var dice = ref line.Dice;

        // Speed wanders a little with the parts that come, and the spindle follows what it is asked for with some delay
        line.Wander += -line.Wander * Dt / 20 + 0.012 * 0.158 * dice.Bell();
        line.Speed += (FullSpeed * line.Factor * (1 + line.Wander) - line.Speed) * Dt / 4;
        var run = line.Speed / FullSpeed;

        if (line.IsOn[(int)Trouble.BearingWear])
        {
            // A bearing wears with the cube of speed, which is why slowing the line buys time
            line.Progress[(int)Trouble.BearingWear] += Dt / WearSeconds * run * run * run;
        }

        if (line.IsOn[(int)Trouble.SlowLeak])
        {
            line.Progress[(int)Trouble.SlowLeak] += Dt / LeakSeconds;
        }

        if (line.IsOn[(int)Trouble.FilterClog])
        {
            line.Progress[(int)Trouble.FilterClog] += Dt / ClogSeconds;
        }

        if (line.IsOn[(int)Trouble.SensorDrift])
        {
            line.Progress[(int)Trouble.SensorDrift] += Dt / DriftSeconds;
        }

        var wearAt = line.Progress[(int)Trouble.BearingWear];
        var wear = wearAt * (0.35 + 0.65 * wearAt);
        var leak = line.Progress[(int)Trouble.SlowLeak];
        var clogAt = line.Progress[(int)Trouble.FilterClog];
        var clog = clogAt * (0.4 + 0.6 * clogAt);
        var drift = 18 * line.Progress[(int)Trouble.SensorDrift];

        var vibration = 0.05 + 2.75 * run * (1 + 1.62 * wear);
        line.BearingFront += (22 + 38 * run * (1 + 0.9 * wear) - line.BearingFront) * Dt / 45;
        line.BearingRear += (22 + 33 * run * (1 + 0.12 * wear) - line.BearingRear) * Dt / 50;
        var power = 8 + 34 * run * (1 + 0.12 * wear);
        var ripple = 0.3 * ((Tick & 31) / 32.0 - 0.5);
        var pressure = 160 - 24 * leak + ripple;
        var flow = 40 * (1 - 0.35 * clog);
        var drop = 0.4 * (1 + 3 * clog);
        line.CoolantTemp += (22 + 2 * run + 9 * clog * run - line.CoolantTemp) * Dt / 30;

        // The dryer is held at 180 degrees as probe A reads it. When A reads too high, the heat is turned down and the dryer really gets colder
        line.Dryer += (180 - drift - line.Dryer) * Dt / 20;

        var rejectsWanted = 1.2 + 0.5 * Math.Max(0, vibration - 3.3) + 0.12 * Math.Max(0, 178 - line.Dryer) + (clog > 0.7 ? 0.8 : 0);
        line.Rejects += (rejectsWanted - line.Rejects) * Dt / 15;

        into[(int)Gauge.Speed] = (float)(line.Speed + 0.12 * dice.Bell());
        into[(int)Gauge.Power] = (float)(power + 0.4 * dice.Bell());
        into[(int)Gauge.BearingFront] = (float)(line.BearingFront + 0.15 * dice.Bell());
        into[(int)Gauge.BearingRear] = (float)(line.BearingRear + 0.15 * dice.Bell());
        into[(int)Gauge.Vibration] = (float)Math.Max(0, vibration + 0.06 * dice.Bell());
        into[(int)Gauge.Pressure] = (float)(pressure + 0.3 * dice.Bell());
        into[(int)Gauge.FilterDrop] = (float)Math.Max(0, drop + 0.012 * dice.Bell());
        into[(int)Gauge.CoolantFlow] = (float)(flow + 0.25 * dice.Bell());
        into[(int)Gauge.CoolantTemp] = (float)(line.CoolantTemp + 0.1 * dice.Bell());
        into[(int)Gauge.DryerA] = (float)(line.Dryer + drift + 0.5 * dice.Bell());
        into[(int)Gauge.DryerB] = (float)(line.Dryer + 0.5 * dice.Bell());
        into[(int)Gauge.Rejects] = (float)Math.Max(0, line.Rejects + 0.06 * dice.Bell());

        if (line.IsOn[(int)Trouble.DeadSensor])
        {
            into[(int)line.Dead] = line.Frozen;
        }

        Protect(number, line, into, notes);
    }

    /// <summary>The plant's own protection: a reading past its alarm limit for a second trips the line.</summary>
    private void Protect(int number, Line line, Span<float> readings, List<FeedNote> notes)
    {
        if (line.StoppedUntil >= 0)
        {
            return;
        }

        Gauge? past = null;

        for (var g = 0; g < Plants.PerLine; g++)
        {
            var sensor = Plants.Sensors[g];

            if (readings[g] > sensor.AlarmHigh || readings[g] < sensor.AlarmLow)
            {
                past = sensor.Gauge;
                break;
            }
        }

        line.Beyond = past == null ? 0 : line.Beyond + 1;

        if (line.Beyond >= Plants.TicksPerSecond)
        {
            line.Beyond = 0;
            Stand(number, line);
            notes.Add(new FeedNote(number, Told.Tripped, past));
        }
    }

    /// <summary>
    /// A line stops, and whatever was wrong on it is put right while it stands. The readings recover during the stop, so the line does not start again past a limit,
    /// and what was done is reported when it starts.
    /// </summary>
    private void Stand(int number, Line line)
    {
        line.Factor = 0;
        line.StoppedUntil = Tick + RepairSeconds * Plants.TicksPerSecond;
        line.LookDue = -1;

        if (line.IsOn[(int)Trouble.BearingWear])
        {
            line.Later.Add(new FeedNote(number, Told.BearingReplaced));
        }

        Mend(number, line, line.Later, alsoBearing: true);
    }

    /// <summary>Puts right what can be put right on a line, and says what was done.</summary>
    /// <returns>Whether anything was.</returns>
    private static bool Mend(int number, Line line, List<FeedNote> notes, bool alsoBearing)
    {
        var isMended = false;

        for (var t = 0; t < line.IsOn.Length; t++)
        {
            var trouble = (Trouble)t;

            if (!line.IsOn[t] || trouble == Trouble.BearingWear && !alsoBearing)
            {
                continue;
            }

            line.IsOn[t] = false;
            line.Progress[t] = 0;
            isMended = true;

            switch (trouble)
            {
                case Trouble.FilterClog:
                    notes.Add(new FeedNote(number, Told.FilterChanged, Gauge.FilterDrop));
                    break;
                case Trouble.SlowLeak:
                    notes.Add(new FeedNote(number, Told.FittingTightened, Gauge.Pressure));
                    break;
                case Trouble.SensorDrift:
                    notes.Add(new FeedNote(number, Told.ProbeReplaced, Gauge.DryerA));
                    break;
                case Trouble.DeadSensor:
                    notes.Add(new FeedNote(number, Told.SensorReplaced, line.Dead));
                    break;
            }
        }

        return isMended;
    }
}
