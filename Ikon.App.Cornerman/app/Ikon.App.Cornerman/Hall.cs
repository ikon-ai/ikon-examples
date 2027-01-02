/// <summary>Things people in the hall say. The numbers follow those of Happened, and go to the pages (state.ts).</summary>
public enum Said
{
    Fighter = 100,
    Coach = 101,
    Announcer = 102,
    Crowd = 103,
    /// <summary>The fighter has heard a voice, but no word yet.</summary>
    Voice = 104,
    Answer = 105,
}

/// <summary>One of the two corners: a fighter, and a person or the computer who coaches.</summary>
public sealed class Corner(int who, Fighter fighter)
{
    public int Who { get; } = who;

    public Fighter Fighter { get; set; } = fighter;

    /// <summary>The page of the coach, or null when the computer sits here.</summary>
    public int? Client { get; set; }

    public string UserId { get; set; } = "";

    /// <summary>Who sat here last. Somebody else never takes over what they said or how their bout goes.</summary>
    public string LastUserId { get; set; } = "";

    public string Coach { get; set; } = "";

    public RivalCoach? Rival { get; set; }

    /// <summary>The language that this corner speaks, both the coach and the fighter.</summary>
    public Language Language { get; set; } = Languages.All[0];

    /// <summary>What was said in this corner since the last bell, the newest last.</summary>
    public List<(bool IsCoach, string Words)> Talk { get; } = [];

    public List<Tactic> Agreed { get; } = [];

    /// <summary>The fighter's career when the bout began.</summary>
    public Career Before { get; set; } = Career.New;

    /// <summary>What the fighter wants to remember of the talk in this bout.</summary>
    public List<string> Notes { get; } = [];

    public bool IsPerson => Client != null;

    /// <summary>When the fighter may say something of their own again.</summary>
    public DateTimeOffset QuietUntil { get; set; }

    /// <summary>When the coach last said something that the fighter understood.</summary>
    public DateTimeOffset HeardAt { get; set; }

    /// <summary>Wrong commands that the fighter has already complained about.</summary>
    public int Blamed { get; set; }

    /// <summary>An AI is thinking about what the coach said.</summary>
    public bool IsThinking { get; set; }

    /// <summary>What the coach said while the fighter was still thinking. Only the newest waits.</summary>
    public string? Waiting { get; set; }

    /// <summary>Long pieces of advice in this bout.</summary>
    public int Advice { get; set; }
}

/// <summary>A ring with its two corners and everybody who looks at it. In a room everybody shares one. Without a room, each window has its own.</summary>
public sealed class Hall
{
    // A server that was busy catches up by at most this many steps
    private const int MostSteps = 20;

    private readonly Lock _gate = new();
    private DateTimeOffset _startedAt;
    private long _steps;

    public Corner[] Corners { get; } = [new(0, new Fighter("", "hippo", "Gumbo", Career.New)), new(1, new Fighter("", "frog", "Pogo", Career.New))];

    public Bout? Bout { get; private set; }

    /// <summary>Counts the bouts, so that nothing of the last one is taken for this one.</summary>
    public int Number { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    /// <summary>The bout of a shared link, which is always against this fighter.</summary>
    public Fighter? Challenger { get; set; }

    /// <summary>The phase that everybody at the ring has been told about.</summary>
    public Phase? Shown { get; set; }

    /// <summary>When the announcer has finished the line that is running.</summary>
    public DateTimeOffset CallsUntil { get; set; }

    /// <summary>The announcer has said that the round is nearly over.</summary>
    public bool IsCounted { get; set; }

    /// <summary>How loud the crowd is for each corner, 0 to 1.</summary>
    public double[] Cheers { get; } = [0, 0];

    public Corner? CornerOf(int client) => Corners.FirstOrDefault(c => c.Client == client);

    public void Open(DateTimeOffset now)
    {
        lock (_gate)
        {
            Bout = new Bout(new Wrestler(Corners[0].Fighter.Creature, Corners[0].Fighter.Career), new Wrestler(Corners[1].Fighter.Creature, Corners[1].Fighter.Career), Random.Shared);
            Number++;
            OpenedAt = now;
            (_startedAt, _steps, Shown, CallsUntil, IsCounted) = (now, 0, null, default, false);

            foreach (var corner in Corners)
            {
                corner.Talk.Clear();
                (corner.Blamed, corner.Advice, corner.HeardAt, corner.QuietUntil) = (0, 0, now, default);
                corner.Agreed.Clear();
                corner.Notes.Clear();
                (corner.Waiting, corner.IsThinking, corner.Before) = (null, false, corner.Fighter.Career);
                corner.Agreed.AddRange(corner.Fighter.Career.Agreed);

                foreach (var tactic in corner.Agreed)
                {
                    Bout.MindOf(corner.Who).Adopt(tactic, double.MaxValue);
                }
            }
        }
    }

    /// <summary>Runs the bout up to now, and returns what happened.</summary>
    public IReadOnlyList<Event> Advance(DateTimeOffset now, Action<int, Command> onRivalShouts)
    {
        lock (_gate)
        {
            if (Bout is not { } bout)
            {
                return [];
            }

            var due = (long)((now - _startedAt).TotalSeconds / Bout.StepSeconds) - _steps;

            if (due > MostSteps)
            {
                _startedAt += TimeSpan.FromSeconds((due - MostSteps) * Bout.StepSeconds);
                due = MostSteps;
            }

            var events = new List<Event>();

            for (; due > 0; due--)
            {
                _steps++;
                events.AddRange(bout.Step());

                foreach (var corner in Corners)
                {
                    Cheers[corner.Who] *= 0.985;

                    if (corner.Rival?.Watch(bout, corner.Who) is { } command)
                    {
                        onRivalShouts(corner.Who, command);
                        bout.MindOf(corner.Who).Hear(bout, corner.Who, command, 0, events);
                    }
                }
            }

            return events;
        }
    }

    /// <summary>A coach's word reaches the fighter. Null when no round is being fought.</summary>
    public (Heard Heard, IReadOnlyList<Event> Events)? Hear(int who, Command command, double loud)
    {
        lock (_gate)
        {
            if (Bout is not { Phase: Phase.Fight } bout)
            {
                return null;
            }

            var events = new List<Event>();
            var heard = bout.MindOf(who).Hear(bout, who, command, loud, events);
            return (heard, events);
        }
    }

    /// <summary>Reads or changes the bout under the lock. Returns the default value when there is no bout.</summary>
    public T? With<T>(Func<Bout, T> action)
    {
        lock (_gate)
        {
            return Bout is { } bout ? action(bout) : default;
        }
    }

    /// <summary>The two agree on something for the next round, which then replaces what they had.</summary>
    public void Agree(int who, IReadOnlyList<Tactic> tactics)
    {
        lock (_gate)
        {
            var corner = Corners[who];
            corner.Agreed.Clear();
            corner.Agreed.AddRange(tactics.Distinct().Take(Tactics.Most));

            if (Bout is { } bout)
            {
                bout.MindOf(who).Forget();

                foreach (var tactic in corner.Agreed)
                {
                    bout.MindOf(who).Adopt(tactic, double.MaxValue);
                }
            }
        }
    }

    public void Say(int who, bool isCoach, string words)
    {
        lock (_gate)
        {
            Corners[who].Talk.Add((isCoach, words));
        }
    }

    public IReadOnlyList<(bool IsCoach, string Words)> TalkOf(int who)
    {
        lock (_gate)
        {
            return [.. Corners[who].Talk];
        }
    }

    public void Cheer(int who)
    {
        lock (_gate)
        {
            Cheers[who] = Math.Min(1, Cheers[who] + 0.12);

            // A loud hall gives heart, and no more than that
            if (Bout is { Phase: Phase.Fight } bout)
            {
                bout.Fighters[who].Nerve = Math.Min(90, bout.Fighters[who].Nerve + 0.6);
            }
        }
    }

    /// <summary>Everything that a page needs to draw this moment.</summary>
    public BoutState? State()
    {
        lock (_gate)
        {
            if (Bout is not { } bout)
            {
                return null;
            }

            var data = bout.Fighters.SelectMany((f, i) => new[]
            {
                f.X, f.Z, f.Vx, f.Vz, f.Facing, f.Balance, f.Ceiling, f.Breath, f.Nerve, f.Trust, (int)f.Move, bout.Time - f.Since, f.Windup, f.Strike, f.Recover, f.Force,
                Math.Max(0, f.BlindUntil - bout.Time), Math.Max(0, f.SulksUntil - bout.Time), f.Aim.X, Cheers[i],
            }).Select(v => (float)v).ToArray();
            return new BoutState
            {
                Bout = Number, Time = (float)bout.Time, Phase = (int)bout.Phase, Round = bout.Round, Blue = bout.Rounds[0], Red = bout.Rounds[1], Winner = bout.Winner,
                Left = (float)Math.Min(999, bout.Left), Pace = (float)bout.Pace, Fighters = MemoryMarshal.AsBytes(data.AsSpan()).ToArray(),
            };
        }
    }
}
