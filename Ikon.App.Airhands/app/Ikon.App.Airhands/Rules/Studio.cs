/// <summary>
/// A workshop: the lump on the bench with the people around it, and during a challenge a lump for each of them.
/// In a room everybody shares one. Without a room, each window has its own.
/// </summary>
public sealed class Studio
{
    /// <summary>The most people who shape at once. Whoever comes after that watches.</summary>
    public const int Seats = 8;

    public const int Bench = 0;

    /// <summary>Two hands, each one byte for what it does and 21 points of three 16-bit numbers.</summary>
    public const int PoseBytes = 2 * (1 + 21 * 6);

    private const int MostToolNumbers = 400;
    private static readonly TimeSpan HandsStay = TimeSpan.FromMilliseconds(600);

    /// <param name="Seat">Also the colour of their hands. -1 for somebody who only watches.</param>
    public sealed record Person(int Client, string UserId, int Seat);

    /// <summary>What goes to one page: a lump, and the hands of the others at it.</summary>
    /// <param name="Heard">How many of this page's messages have shaped the glass so far.</param>
    public sealed record Telling(int Client, int Lump, int Tick, int Heard, byte[] Grains, byte[] Hands);

    private sealed class Glass(Lump lump)
    {
        public Lump Lump { get; } = lump;
        public int Tick { get; set; } = 1;
        public bool IsAwake { get; set; } = true;
        public int Calm { get; set; }
        public int Told { get; set; }
    }

    private sealed class Reach(DateTimeOffset now)
    {
        public byte[] Pose { get; set; } = [];
        public DateTimeOffset At { get; set; }
        public Inbox Inbox { get; } = new(now);
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<int, Glass> _glass = new() { [Bench] = new Glass(new Lump()) };
    private readonly Dictionary<int, Person> _people = [];

    // What pages send is only put in line here, so that the connection never waits for the glass. The beat shapes with it
    private readonly ConcurrentDictionary<int, Reach> _reaches = new();
    private readonly ConcurrentQueue<(Person Who, Reach Reach, int Number, int[] Tools)> _line = new();
    private volatile IReadOnlyDictionary<int, Person> _seated = new Dictionary<int, Person>();
    private int _beat;

    public Finish Finish { get; private set; } = Finish.Raw;

    /// <summary>Counts the finishes, so that a page knows a new one from one it has shown.</summary>
    public int FinishNo { get; private set; }

    /// <summary>Counts the lumps that have been on the bench. What was asked about one lump is not done to the next.</summary>
    public int BenchNo { get; private set; }

    public Round Round { get; private set; } = Round.None;

    /// <summary>An AI is choosing colours.</summary>
    public bool IsGlazing { get; set; }

    /// <summary>What Wick says now, and a number that tells two lines with the same words apart.</summary>
    public (string Words, int No) Line { get; private set; } = ("", 0);

    public IReadOnlyList<Person> People
    {
        get
        {
            lock (_gate)
            {
                return [.. _people.Values.OrderBy(p => p.Seat < 0 ? int.MaxValue : p.Seat)];
            }
        }
    }

    public bool IsEmpty => People.Count == 0;

    public Person Join(int client, string userId, DateTimeOffset now)
    {
        lock (_gate)
        {
            var taken = _people.Values.Select(p => p.Seat).ToHashSet();
            var seat = Enumerable.Range(0, Seats).Where(s => !taken.Contains(s)).DefaultIfEmpty(-1).First();
            _reaches[client] = new Reach(now);
            _people[client] = new Person(client, userId, seat);
            _seated = new Dictionary<int, Person>(_people);
            return _people[client];
        }
    }

    public void Leave(int client)
    {
        lock (_gate)
        {
            if (!_people.Remove(client, out var person))
            {
                return;
            }

            _reaches.TryRemove(client, out _);
            _seated = new Dictionary<int, Person>(_people);

            if (person.Seat < 0)
            {
                return;
            }

            foreach (var glass in _glass.Values)
            {
                glass.Lump.LetGo(person.Seat);
                glass.IsAwake = true;
            }

            Round = RoundRules.Leave(Round, person.Seat);
            _glass.Remove(person.Seat + 1);

            if (Round.Stage == RoundStage.None)
            {
                DropOwn();
            }
        }
    }

    public Person? Find(int client)
    {
        lock (_gate)
        {
            return _people.GetValueOrDefault(client);
        }
    }

    /// <summary>Which lump somebody is at: their own during a challenge they are in, until the guesses are shown, and the bench otherwise.</summary>
    public int LumpOf(Person person) => Round.Stage is RoundStage.Shaping or RoundStage.Guessing && person.Seat >= 0 && Round.Has(person.Seat) ? person.Seat + 1 : Bench;

    /// <summary>Takes in what somebody's hands did and where they are. The next beat shapes their lump with it.</summary>
    /// <param name="number">The page's number for this message, counting up from 1.</param>
    /// <param name="tools">16-bit numbers as packTools in lump.js writes them.</param>
    /// <returns>False when it was refused: from a watcher, too much, or too often. The page still hears that its number was dealt with.</returns>
    public bool Shape(int client, int number, ReadOnlySpan<byte> tools, ReadOnlySpan<byte> pose, DateTimeOffset now)
    {
        if (!_seated.TryGetValue(client, out var person) || !_reaches.TryGetValue(client, out var reach))
        {
            return false;
        }

        var isSound = tools.Length % 2 == 0 && tools.Length / 2 <= MostToolNumbers && (pose.Length == 0 || pose.Length == PoseBytes);

        if (!reach.Inbox.Take(number, person.Seat >= 0 && isSound, now))
        {
            return false;
        }

        if (pose.Length > 0)
        {
            reach.Pose = pose.ToArray();
            reach.At = now;
        }

        var numbers = new int[tools.Length / 2];

        for (var i = 0; i < numbers.Length; i++)
        {
            numbers[i] = BinaryPrimitives.ReadInt16LittleEndian(tools[(i * 2)..]);
        }

        _line.Enqueue((person, reach, number, numbers));
        return true;
    }

    /// <summary>One thirtieth of a second: glass that moves comes nearer its rest, and every second beat the pages are told.</summary>
    /// <param name="isBusy">The server is behind, so the glass settles half as fast.</param>
    public IReadOnlyList<Telling> Beat(DateTimeOffset now, bool isBusy)
    {
        lock (_gate)
        {
            _beat++;

            while (_line.TryDequeue(out var said))
            {
                said.Reach.Inbox.Used(said.Number);

                // Nobody shapes while the guesses are being made or shown
                if (said.Tools.Length > 0 && Round.Stage is not (RoundStage.Guessing or RoundStage.Shown) && _glass.TryGetValue(LumpOf(said.Who), out var shaped))
                {
                    shaped.Lump.Apply(said.Tools, said.Who.Seat);
                    shaped.IsAwake = true;
                    shaped.Calm = 0;
                }
            }

            foreach (var glass in _glass.Values.Where(g => g.IsAwake))
            {
                glass.Lump.Settle(isBusy ? 1 : 2);
                glass.Tick++;
                glass.Calm = glass.Lump.Moved < 2e-4 ? glass.Calm + 1 : 0;
                glass.IsAwake = glass.Calm < 30;
            }

            if (_beat % 2 != 0)
            {
                return [];
            }

            var tellings = new List<Telling>();
            var packed = new Dictionary<int, byte[]>();

            foreach (var person in _people.Values)
            {
                var id = LumpOf(person);

                if (!_glass.TryGetValue(id, out var glass))
                {
                    continue;
                }

                var hands = new List<byte>();

                foreach (var other in _people.Values.Where(o => o.Client != person.Client && o.Seat >= 0 && LumpOf(o) == id))
                {
                    if (_reaches.TryGetValue(other.Client, out var reach) && now - reach.At < HandsStay && reach.Pose.Length == PoseBytes)
                    {
                        hands.Add((byte)other.Seat);
                        hands.AddRange(reach.Pose);
                    }
                }

                // Glass at rest is told once a second, for a page that missed the last word about it
                var isDue = glass.Told != glass.Tick || _beat % 30 == 0;

                if (!isDue && hands.Count == 0)
                {
                    continue;
                }

                if (isDue && !packed.ContainsKey(id))
                {
                    packed[id] = new Shape(glass.Lump.Pack()).ToBytes();
                }

                tellings.Add(new Telling(person.Client, id, glass.Tick, _reaches.TryGetValue(person.Client, out var own) ? own.Inbox.Heard : 0, isDue ? packed[id] : [], [.. hands]));
            }

            foreach (var id in packed.Keys)
            {
                _glass[id].Told = _glass[id].Tick;
            }

            return tellings;
        }
    }

    /// <summary>A lump as it is now, or null when there is no such lump.</summary>
    public Shape? ShapeOf(int lump)
    {
        lock (_gate)
        {
            return _glass.TryGetValue(lump, out var glass) ? new Shape(glass.Lump.Pack()) : null;
        }
    }

    /// <param name="finish">Already checked.</param>
    /// <param name="benchNo">The lump the finish was chosen for.</param>
    /// <returns>False when another lump is on the bench by now. It keeps its own finish.</returns>
    public bool Glaze(Finish finish, int benchNo)
    {
        lock (_gate)
        {
            if (benchNo != BenchNo)
            {
                return false;
            }

            Finish = finish;
            FinishNo++;
            return true;
        }
    }

    /// <summary>The lump on the bench and its finish, when it is still the lump with this number.</summary>
    public (Shape Shape, Finish Finish)? BenchAs(int benchNo)
    {
        lock (_gate)
        {
            return benchNo == BenchNo ? (new Shape(_glass[Bench].Lump.Pack()), Finish) : null;
        }
    }

    public void Say(string words)
    {
        lock (_gate)
        {
            Line = (words, Line.No + 1);
        }
    }

    /// <summary>A new round lump on the bench, without colour.</summary>
    public void StartAgain()
    {
        lock (_gate)
        {
            _glass[Bench] = new Glass(new Lump()) { Tick = _glass[Bench].Tick + 2000 };
            Finish = Finish.Raw;
            FinishNo++;
            BenchNo++;
        }
    }

    /// <summary>Puts a piece from a shelf on the bench, to shape on.</summary>
    public void Put(Shape shape, Finish finish)
    {
        lock (_gate)
        {
            _glass[Bench] = new Glass(new Lump(shape.Numbers)) { Tick = _glass[Bench].Tick + 2000 };
            Finish = finish;
            FinishNo++;
            BenchNo++;
        }
    }

    /// <returns>Null when a challenge is going on already, or nobody here can shape.</returns>
    public Round? StartRound(int pick, DateTimeOffset now)
    {
        lock (_gate)
        {
            var seats = _people.Values.Where(p => p.Seat >= 0).Select(p => p.Seat).ToList();

            if (RoundRules.WhyNotStart(Round) != null || seats.Count == 0)
            {
                return null;
            }

            DropOwn();

            foreach (var seat in seats)
            {
                _glass[seat + 1] = new Glass(new Lump());
            }

            return Round = RoundRules.Start(seats, pick, now);
        }
    }

    /// <returns>The lump of each seat when the time has just run out, or null.</returns>
    public IReadOnlyDictionary<int, Shape>? EndShaping(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!RoundRules.IsTimeUp(Round, now))
            {
                return null;
            }

            foreach (var person in _people.Values.Where(p => p.Seat >= 0))
            {
                _glass.GetValueOrDefault(person.Seat + 1)?.Lump.LetGo(person.Seat);
            }

            Round = RoundRules.Guess(Round);
            return Round.Entries.Where(e => _glass.ContainsKey(e.Seat + 1)).ToDictionary(e => e.Seat, e => new Shape(_glass[e.Seat + 1].Lump.Pack()));
        }
    }

    public void ShowGuesses(IReadOnlyDictionary<int, string> guesses, int funniest)
    {
        lock (_gate)
        {
            Round = RoundRules.Show(Round, guesses, funniest);
        }
    }

    /// <summary>Back to the bench.</summary>
    public void EndRound()
    {
        lock (_gate)
        {
            if (Round.Stage is RoundStage.Shown or RoundStage.None)
            {
                Round = Round.None;
                DropOwn();
            }
        }
    }

    private void DropOwn()
    {
        foreach (var id in _glass.Keys.Where(k => k != Bench).ToList())
        {
            _glass.Remove(id);
        }
    }
}
