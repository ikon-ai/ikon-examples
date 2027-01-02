/// <summary>One moment of a ride, as the server rode it.</summary>
public readonly record struct Mark(int Steps, double X, double Y, double S, double Heading, double Edge, double Crouch, double Spun, double Speed, bool IsAir, bool IsFallen, bool IsDone)
{
    /// <summary>The time from the start to the finish line, in seconds. 0 until then.</summary>
    public double Time { get; init; }

    public int Gates { get; init; }

    /// <summary>Half turns in the best jump that was landed.</summary>
    public int HalfTurns { get; init; }

    /// <summary>Seconds of flight in the longest jump that was landed.</summary>
    public double LongestAir { get; init; }
}

/// <summary>What a rider does during one step of a ride.</summary>
/// <param name="Lean">-100 to 100.</param>
/// <param name="Crouch">0 to 100.</param>
/// <param name="Flags">JUMP, SPIN_RIGHT and SPIN_LEFT in slope.js, and ArmsOut.</param>
/// <param name="ArmLeft">How high the arm is: 0 hangs down and 250 is straight up. Only for show.</param>
public readonly record struct Hands(int Lean, int Crouch, int Flags, byte ArmLeft, byte ArmRight)
{
    public const int Size = 5;
    public const int ArmsOut = 8;

    public static Hands Read(ReadOnlySpan<byte> bytes) => new((sbyte)bytes[0], bytes[1], bytes[2], bytes[3], bytes[4]);
}

/// <summary>How a ride by the app's own pilot went.</summary>
public sealed record TrialRide(bool IsDone, double Time, int Gates, int Falls);

/// <summary>
/// A slope the server can ride on. It runs rules/slope.js, the same file that the browser rides with, so both come to the same time.
/// </summary>
public sealed class Snow
{
    private static readonly string Rules = ReadRules();

    private readonly Lock _one = new();
    private readonly Engine _engine = new();
    private readonly JsValue _slope;
    private readonly JsValue _newRide;
    private readonly JsValue _play;
    private readonly JsValue _mark;
    private readonly JsValue _tryOut;

    public Snow(Mountain mountain)
    {
        _engine.Modules.Add("slope", Rules);
        var rules = _engine.Modules.Import("slope");
        _newRide = rules.Get("newRide");
        _play = rules.Get("play");
        _mark = rules.Get("mark");
        _tryOut = rules.Get("tryOut");
        _slope = _engine.Invoke(rules.Get("makeSlope"), new JsonParser(_engine).Parse(MountainRules.ToJson(mountain)));
    }

    /// <summary>Rides the whole run once, to prove that it can be finished.</summary>
    public TrialRide TryOut()
    {
        lock (_one)
        {
            var ride = _engine.Invoke(_tryOut, _slope).AsObject();
            return new TrialRide(ride.Get("done").AsBoolean(), ride.Get("time").AsNumber(), (int)ride.Get("gates").AsNumber(), (int)ride.Get("falls").AsNumber());
        }
    }

    public Descent Start()
    {
        lock (_one)
        {
            return new Descent(this, _engine.Invoke(_newRide, _slope));
        }
    }

    /// <summary>One person's way down.</summary>
    public sealed class Descent
    {
        private readonly Snow _snow;
        private readonly JsValue _ride;

        internal Descent(Snow snow, JsValue ride)
        {
            _snow = snow;
            _ride = ride;
            Now = Read();
        }

        public Mark Now { get; private set; }

        public Mark Play(Hands hands)
        {
            lock (_snow._one)
            {
                _snow._engine.Invoke(_snow._play, _snow._slope, _ride, hands.Lean, hands.Crouch, hands.Flags);
                return Now = Read();
            }
        }

        private Mark Read()
        {
            var values = _snow._engine.Invoke(_snow._mark, _ride).AsArray();
            double At(uint i) => values.Get(i).AsNumber();
            return new Mark((int)At(0), At(1), At(2), At(3), At(4), At(5), At(6), At(7), At(8), At(9) > 0, At(10) > 0, At(11) > 0)
            {
                Time = At(12),
                Gates = (int)At(13),
                HalfTurns = (int)At(14),
                LongestAir = At(15),
            };
        }
    }

    private static string ReadRules()
    {
        using var reader = new StreamReader(typeof(Snow).Assembly.GetManifestResourceStream("slope.js")!);
        return reader.ReadToEnd();
    }
}
