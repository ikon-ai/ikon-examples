/// <summary>A corner of a track.</summary>
/// <param name="From">Where it begins, as a part of the lap.</param>
/// <param name="IsRight">Whether it goes to the right.</param>
/// <param name="Angle">How far it turns, in degrees.</param>
public sealed record Turn(int Number, double From, double To, bool IsRight, double Angle);

/// <summary>Something that happened during one step of a race, as drive.js tells it.</summary>
/// <param name="Other">The other car, or -1. For a lap this is its number.</param>
/// <param name="Power">How hard a hit was, in metres a second. For a lap or a finish these are seconds.</param>
public readonly record struct Happening(string Type, int Seat, int Other, double Power);

/// <summary>One car as the server sees it.</summary>
/// <param name="Progress">Laps driven, so 1.5 is the middle of the second lap. Below 0 on the grid.</param>
/// <param name="Done">Seconds from the start to the finish, or 0.</param>
/// <param name="Draft">How deep it is in the tow of another car, 0 to 1.</param>
public readonly record struct CarNow(double Progress, double Done, double Speed, double Draft, bool IsBoosting, float X, float Y, float Z, float Heading, float Steer, float Slide);

/// <summary>How a lap by the app's own driver went.</summary>
public sealed record TrialLap(bool IsDone, double Time, int Walls, int Crashes, double Slowest);

/// <summary>
/// A road the server can race on. It runs rules/drive.js, the same file that the browser draws with, so both agree on where the cars are.
/// </summary>
public sealed class Road
{
    /// <summary>Steps in a second. RATE in drive.js.</summary>
    public const int Rate = 60;

    /// <summary>Steps before the start, while the lights are on. GO in drive.js.</summary>
    public const int Go = 4 * Rate;

    private static readonly string Rules = ReadRules();

    // One engine runs one thing at a time
    private readonly Lock _one = new();
    private readonly Engine _engine = new();
    private readonly JsValue _rules;
    private readonly JsValue _track;

    public Road(Track track)
    {
        Track = track;
        _engine.Modules.Add("drive", Rules);
        _rules = _engine.Modules.Import("drive");
        _track = Call("makeTrack", new JsonParser(_engine).Parse(TrackRules.ToJson(track)));
        Length = _track.Get("length").AsNumber();
        Points = (int)_track.Get("n").AsNumber();
        Turns = [.. _track.Get("turns").AsArray().Select((t, i) => new Turn(i + 1, t.Get("from").AsNumber() / Points, t.Get("to").AsNumber() / Points, t.Get("way").AsNumber() > 0, t.Get("angle").AsNumber() * 180 / Math.PI))];
    }

    public Track Track { get; }

    /// <summary>Metres around.</summary>
    public double Length { get; }

    /// <summary>How many points drive.js made of the road.</summary>
    public int Points { get; }

    public IReadOnlyList<Turn> Turns { get; }

    /// <summary>The corner at a part of the lap, or the last one before it, because a car that loses a corner stops after it.</summary>
    public Turn? TurnAt(double progress)
    {
        var at = progress - Math.Floor(progress);
        // A corner may go on across the line
        return Turns.LastOrDefault(t => t.From <= at) ?? Turns.LastOrDefault();
    }

    public double[] Numbers(string name)
    {
        lock (_one)
        {
            return [.. _track.Get(name).AsArray().Select(v => v.AsNumber())];
        }
    }

    /// <summary>Drives one lap, to prove that it can be done.</summary>
    public TrialLap TryOut()
    {
        lock (_one)
        {
            var trial = Call("tryOut", _track);
            return new TrialLap(trial.Get("isDone").AsBoolean(), trial.Get("time").AsNumber(), (int)trial.Get("walls").AsNumber(), (int)trial.Get("crashes").AsNumber(), trial.Get("slowest").AsNumber());
        }
    }

    public Run Start(int laps, int seats)
    {
        lock (_one)
        {
            return new Run(this, Call("newRace", _track, laps, seats));
        }
    }

    private JsValue Call(string name, params JsValue[] with) => _engine.Invoke(_rules.Get(name), with);

    /// <summary>One race on the road.</summary>
    public sealed class Run
    {
        private const int Looked = 11;

        private readonly Road _road;
        private readonly JsValue _race;

        internal Run(Road road, JsValue race)
        {
            _road = road;
            _race = race;
            Cars = Look();
        }

        /// <summary>Steps since the lights came on.</summary>
        public int Tick { get; private set; }

        /// <summary>Seconds since the start. Below 0 while the lights are on.</summary>
        public double Time => (Tick - Go) / (double)Rate;

        public IReadOnlyList<CarNow> Cars { get; private set; }

        /// <summary>Hands a car to a computer, or to a person.</summary>
        public void Sit(int seat, bool isAuto)
        {
            lock (_road._one)
            {
                _road.Call("sit", _race, seat, isAuto);
            }
        }

        /// <summary>What a person does with a car from now on.</summary>
        public void Hold(int seat, int hand, int flags)
        {
            lock (_road._one)
            {
                _road.Call("hold", _race, seat, hand, flags);
            }
        }

        public IReadOnlyList<Happening> Step()
        {
            lock (_road._one)
            {
                _road.Call("step", _race);
                Tick++;
                Cars = Look();
                var events = _race.Get("events").AsArray();
                return events.Length == 0 ? [] : [.. events.Select(e => new Happening(e.Get("type").AsString(), (int)e.Get("seat").AsNumber(), (int)e.Get("other").AsNumber(), e.Get("power").AsNumber()))];
            }
        }

        /// <summary>Every car in full, for the browsers: the fields of FIELDS in drive.js as float32, little-endian.</summary>
        public byte[] Save()
        {
            lock (_road._one)
            {
                var numbers = _road.Call("save", _race).AsArray();
                var bytes = new byte[numbers.Length * 4];

                for (uint i = 0; i < numbers.Length; i++)
                {
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan((int)i * 4), (float)numbers.Get(i).AsNumber());
                }

                return bytes;
            }
        }

        private CarNow[] Look()
        {
            var all = _road.Call("look", _race).AsArray();
            var cars = new CarNow[all.Length / Looked];
            double At(int car, int i) => all.Get((uint)(car * Looked + i)).AsNumber();

            for (var c = 0; c < cars.Length; c++)
            {
                cars[c] = new CarNow(At(c, 0), At(c, 1), At(c, 2), At(c, 3), At(c, 4) > 0, (float)At(c, 5), (float)At(c, 6), (float)At(c, 7), (float)At(c, 8), (float)At(c, 9), (float)At(c, 10));
            }

            return cars;
        }
    }

    private static string ReadRules()
    {
        using var reader = new StreamReader(typeof(Road).Assembly.GetManifestResourceStream("drive.js")!);
        return reader.ReadToEnd();
    }
}
