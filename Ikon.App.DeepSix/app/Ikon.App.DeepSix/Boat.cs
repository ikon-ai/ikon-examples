/// <summary>A boat with its dive and everybody on board. In a room everybody shares one. Without a room, each window has its own.</summary>
public sealed class Boat
{
    /// <summary>What the captain says is a cue of this kind. The numbers below it are those of What.</summary>
    public const int CaptainCue = 100;

    // A server that was busy catches up by at most this many steps
    private const int MostSteps = 30;

    // A person who has not touched their station for this long gets a computer hand until they touch it again
    public const double IdleSeconds = 25;

    private readonly Lock _gate = new();
    private readonly Hand[] _hands = new Hand[4];
    private readonly double[] _touchedAt = new double[4];
    private readonly long[] _claimedAt = new long[4];
    private DateTimeOffset _startedAt;
    private long _steps;
    private long _claims;

    public Dive? Dive { get; private set; }

    /// <summary>How fast time runs. Only a local run sets it, for whoever wants to look at an ending without diving for six minutes.</summary>
    public double Pace { get; set; } = 1;

    public Bridge Bridge { get; private set; } = new();

    public Logbook Logbook { get; private set; } = new();

    /// <summary>Who began this dive, and the vote about beginning again. Read and changed only under the lock, from outside through Decide.</summary>
    private Restart Restart { get; } = new();

    /// <summary>Counts the dives, so that a late message or AI line from the last dive is not used in this one.</summary>
    public int Number { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>When the pages were last told what a dive that has ended looks like.</summary>
    public DateTimeOffset ToldAt { get; set; }

    /// <summary>The page that stands at each station, or null for a computer hand.</summary>
    public int?[] Holders { get; } = new int?[4];

    /// <summary>The user of each holder, to count what the captain's AI costs.</summary>
    public string[] HolderUsers { get; } = ["", "", "", ""];

    /// <summary>Everybody who stood at a station in this dive. Its log is theirs.</summary>
    public HashSet<string> Crew { get; } = [];

    /// <summary>The log of the dive that has ended, and the id of its link once it is saved.</summary>
    public DiveLog? Log { get; set; }

    public string? LogId { get; set; }

    /// <summary>Lines that an AI has written ahead for an order that still stood then, by the order's key.</summary>
    public ConcurrentDictionary<string, (string Words, double At, string UserId)> Written { get; } = new();

    public double WroteAt { get; set; }

    /// <summary>The mission that a link asked for. The first dive of this boat uses it.</summary>
    public Mission? Wanted { get; set; }

    /// <summary>Whether the app has given up on saving the log.</summary>
    public bool IsLogLost { get; set; }

    public bool IsWriting { get; set; }

    public bool IsAnswering { get; set; }

    /// <summary>Stations whose person the captain has already called back.</summary>
    public bool[] IsCalled { get; } = new bool[4];

    /// <param name="starter">The user who began it, or null when it began by itself.</param>
    public void Open(Mission mission, DateTimeOffset now, string? starter)
    {
        lock (_gate)
        {
            Dive = new Dive(mission, Random.Shared.Next());
            Restart.Began(starter);
            (Bridge, Logbook) = (new Bridge(), new Logbook());
            Number++;
            (OpenedAt, EndedAt, _startedAt, _steps, Log, LogId, WroteAt, IsWriting, IsAnswering, IsLogLost) = (now, null, now, 0, null, null, 0, false, false, false);
            Written.Clear();
            Crew.Clear();

            for (var i = 0; i < 4; i++)
            {
                _hands[i] = new Hand((Station)i, Skill.StandIn, Random.Shared);
                (_touchedAt[i], IsCalled[i]) = (0, false);

                if (Holders[i] != null)
                {
                    Crew.Add(HolderUsers[i]);
                }
            }
        }
    }

    /// <summary>Everybody has gone: the dive is over, and whoever comes next begins a new one.</summary>
    public void Close()
    {
        lock (_gate)
        {
            (Dive, Log, LogId, EndedAt, Wanted) = (null, null, null, null, null);
            Restart.Began(null);
            Written.Clear();
            Crew.Clear();
        }
    }

    /// <summary>Whether nobody has touched the station for a while. A hand that holds a sprung lever is still there, however long it holds it.</summary>
    public bool IsIdle(Station station) => Dive is { } dive && dive.Time - _touchedAt[(int)station] > IdleSeconds && !Controls.Sprung.Any(c => Controls.StationOf(c) == station && dive[c] != 0);

    /// <summary>The hand is gone from a station, so what it held goes back.</summary>
    private void LetGo(int station)
    {
        (Holders[station], HolderUsers[station]) = (null, "");

        foreach (var control in Controls.Sprung.Where(c => (int)Controls.StationOf(c) == station))
        {
            Dive?.Set(control, 0);
        }
    }

    /// <summary>Runs the dive up to now, and returns what happened.</summary>
    public IReadOnlyList<Happening> Advance(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (Dive is not { Ending: Ending.None } dive)
            {
                return [];
            }

            var due = (long)((now - _startedAt).TotalSeconds * Pace / global::Dive.Dt) - _steps;

            var most = (long)(MostSteps * Pace);

            if (due > most)
            {
                _startedAt += TimeSpan.FromSeconds((due - most) * global::Dive.Dt / Pace);
                due = most;
            }

            var events = new List<Happening>();

            for (; due > 0 && dive.Ending == Ending.None; due--)
            {
                _steps++;

                for (var i = 0; i < 4; i++)
                {
                    if (Holders[i] == null || IsIdle((Station)i))
                    {
                        _hands[i].Act(dive);
                    }
                }

                var happened = dive.Step();
                Logbook.Watch(dive, happened);

                foreach (var happening in happened)
                {
                    Bridge.Hear(happening);
                }

                events.AddRange(happened);
            }

            if (dive.Ending != Ending.None)
            {
                EndedAt = now;
                Log = Logbook.Log(dive, [.. Holders.Select(h => h != null)]);
            }

            return events;
        }
    }

    /// <summary>A person moves a control. The first touch of a free station takes it.</summary>
    /// <param name="most">How many stations one page may hold.</param>
    /// <returns>Whether who holds what has changed.</returns>
    public bool Move(int client, string userId, Control control, double value, int most)
    {
        lock (_gate)
        {
            if (Dive is not { Ending: Ending.None } dive)
            {
                return false;
            }

            var station = (int)Controls.StationOf(control);
            var isChanged = false;

            if (Holders[station] == null)
            {
                var mine = Enumerable.Range(0, 4).Where(i => Holders[i] == client).OrderBy(i => _claimedAt[i]).ToList();

                // Who takes one more than they may hold lets go of the one they took first
                for (var i = 0; mine.Count - i >= most; i++)
                {
                    LetGo(mine[i]);
                }

                (Holders[station], HolderUsers[station], _claimedAt[station]) = (client, userId, ++_claims);
                Crew.Add(userId);
                isChanged = true;
            }
            else if (Holders[station] != client)
            {
                return false;
            }

            (_touchedAt[station], IsCalled[station]) = (dive.Time, false);
            dive.Set(control, value);
            return isChanged;
        }
    }

    /// <returns>Whether the page held anything.</returns>
    public bool Leave(int client)
    {
        lock (_gate)
        {
            var held = false;

            for (var i = 0; i < 4; i++)
            {
                if (Holders[i] == client)
                {
                    LetGo(i);
                    held = true;
                }
            }

            return held;
        }
    }

    /// <summary>Somebody has deleted their data: they let go of their stations, and the log of this dive is not theirs.</summary>
    public void Forget(string userId)
    {
        lock (_gate)
        {
            Crew.Remove(userId);

            for (var i = 0; i < 4; i++)
            {
                if (HolderUsers[i] == userId)
                {
                    LetGo(i);
                }
            }

            foreach (var key in Written.Where(w => w.Value.UserId == userId).Select(w => w.Key).ToList())
            {
                Written.TryRemove(key, out _);
            }
        }
    }

    /// <summary>Reads or changes who may begin again, under the lock.</summary>
    public T Decide<T>(Func<Restart, T> action)
    {
        lock (_gate)
        {
            return action(Restart);
        }
    }

    /// <summary>Reads or changes the dive under the lock. Returns the default value when there is no dive.</summary>
    public T? With<T>(Func<Dive, T> action)
    {
        lock (_gate)
        {
            return Dive is { } dive ? action(dive) : default;
        }
    }

    /// <summary>Everything that a page needs to draw this moment.</summary>
    public DiveState? State()
    {
        lock (_gate)
        {
            return Dive is not { } dive ? null : new DiveState { Dive = Number, Time = (float)dive.Time, Ending = (int)dive.Ending, Values = MemoryMarshal.AsBytes(Picture.Of(dive).AsSpan()).ToArray() };
        }
    }
}
