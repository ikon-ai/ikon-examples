/// <summary>The whole herd runs to the right and has to get through the gap in each fence. It goes where the average of all phones steers it.</summary>
public sealed class Run : IRound
{
    public const int Gates = 8;

    /// <summary>The step at which the herd reaches the first fence, and the steps from one fence to the next.</summary>
    public const int First = 80;
    public const int Apart = 60;

    /// <summary>How fast the herd moves across when everybody steers fully one way, in halves of the field a second.</summary>
    public const float Speed = 0.85f;

    private const float Grip = 5f;

    // How far from the middle a gap can be. A herd pressed against the edge of the field is at 1, which is outside the widest gap there
    private const float Reach = 0.65f;

    /// <summary>
    /// How much narrower the gaps are for a herd of this size, as a share of their full width. The average of many phones hardly wavers, so a
    /// big herd would get through gaps that are a real test for twenty people. Measured with computer herds: about 6.7 of 8 gaps with 20
    /// animals, 6.4 with 60 and 5.2 with 300 or more.
    /// </summary>
    public static float Narrow(int herd) => Math.Clamp(1f - 0.6f * MathF.Log10(Math.Max(1, herd) / 20f), 0.35f, 1f);

    /// <param name="herd">How many animals are awake when the round opens.</param>
    public Run(ref Dice dice, int herd = 1)
    {
        var center = dice.Between(-0.5f, 0.5f);

        for (var i = 0; i < Gates; i++)
        {
            if (i > 0)
            {
                // Far enough from the last gap that nobody gets through by holding still
                var jump = dice.Between(0.5f, 1.0f);
                var down = center + jump <= Reach;
                var up = center - jump >= -Reach;
                center += down && (!up || dice.Roll() < 0.5f) ? jump : -jump;
                center = Math.Clamp(center, -Reach, Reach);
            }

            Course[i] = (center, (0.26f - 0.12f * i / (Gates - 1)) * Narrow(herd));
        }
    }

    /// <summary>The middle of each gap, -1 at the top of the field to 1 at the bottom, and half its width.</summary>
    public (float Center, float Half)[] Course { get; } = new (float, float)[Gates];

    /// <summary>Where the middle of the herd is, -1 to 1.</summary>
    public float X { get; private set; }

    public float V { get; private set; }

    /// <summary>The average of all phones, -1 to 1.</summary>
    public float Mean { get; private set; }

    /// <summary>The next fence.</summary>
    public int Next { get; private set; }

    public int Passed { get; private set; }

    public int Streak { get; private set; }

    /// <summary>0 before the first fence, then 1 when the herd got through the last one and 2 when it didn't.</summary>
    public int Last { get; private set; }

    public Kind Kind => Kind.Run;

    public int Length => GateTick(Gates - 1) + 60;

    public bool IsOver => false;

    public static int GateTick(int gate) => First + Apart * gate;

    /// <returns>Whether steering like this takes the herd where it has to go.</returns>
    public static bool Helps(int steer, float need, float half) =>
        Math.Abs(need) <= half * 0.5f ? Math.Abs(steer) < 30 : Math.Abs(steer) >= 20 && Math.Sign(steer) == Math.Sign(need);

    public void Step(Show show, int at)
    {
        var (sum, awake) = (0, 0);
        var gate = Next < Gates ? Course[Next] : (Center: X, Half: 1f);
        var need = gate.Center - X;

        foreach (var animal in show.Herd.All)
        {
            if (!show.IsAwake(animal))
            {
                continue;
            }

            awake++;
            sum += animal.Steer;

            if (Next < Gates)
            {
                animal.Played++;
                animal.Help += Helps(animal.Steer, need, gate.Half) ? 1 : 0;
            }
        }

        Mean = awake == 0 ? 0 : sum / (100f * awake);
        const float Dt = 1f / Show.Rate;
        V += (Mean * Speed - V) * Math.Min(1f, Grip * Dt);
        X += V * Dt;

        if (Math.Abs(X) > 1f)
        {
            (X, V) = (Math.Sign(X), 0);
        }

        if (Next < Gates && at >= GateTick(Next))
        {
            if (Math.Abs(X - gate.Center) <= gate.Half)
            {
                Passed++;
                Streak++;
                Last = 1;
                show.News.Add(new News(What.GatePassed, Next + 1, Streak));
            }
            else
            {
                Streak = 0;
                Last = 2;
                show.News.Add(new News(What.GateMissed, Next + 1));
            }

            Next++;
        }
    }

    public void Hear(Show show, Animal animal, ReadOnlySpan<byte> beats)
    {
    }

    public void Score(Show show)
    {
        var (help, played) = (new float[Teams.Count], new int[Teams.Count]);

        foreach (var animal in show.Herd.All)
        {
            if (animal.Played == 0)
            {
                continue;
            }

            var share = (float)animal.Help / animal.Played;
            help[animal.Team] += share;
            played[animal.Team]++;
            animal.Gained = (int)MathF.Round(30 * share) + 5 * Passed;
        }

        for (var team = 0; team < Teams.Count; team++)
        {
            // Everybody shares the herd's luck, and a team that steered well gets more
            show.Gained[team] = played[team] == 0 ? 0 : (int)MathF.Round(60f * Passed / Gates + 40f * help[team] / played[team]);
        }

        show.News.Add(new News(What.RunDone, Passed, Gates));
    }

    public void Write(Packer to)
    {
        to.Short((int)MathF.Round(X * 10000));
        to.Short((int)MathF.Round(V * 1000));
        to.Byte((int)MathF.Round(Mean * 100));
        to.Byte(Next);
        to.Byte(Passed);
        to.Byte(Last);

        foreach (var (center, half) in Course)
        {
            to.Byte((int)MathF.Round(center * 100));
            to.Byte((int)MathF.Round(half * 200));
        }
    }
}

/// <summary>Red and Gold pull against Blue and Green. A side pulls with its taps for each person, so a smaller side is not weaker.</summary>
public sealed class Rope : IRound
{
    /// <summary>How far one tap for each person on a side moves the rope, when 1 is all the way.</summary>
    public const float Give = 0.1f;

    private readonly bool[] _wasNear = new bool[Teams.Sides];
    private int _lead = -1;
    private int _ended;

    public Rope(ref Dice dice)
    {
        for (var side = 0; side < Teams.Sides; side++)
        {
            Surge[side] = (dice.Between(0f, MathF.Tau), dice.Between(28f, 55f));
        }
    }

    /// <summary>When each side of a computer crowd pulls harder: where its wave begins, and how slow it is: a whole wave takes about 6.3 times <c>Steps</c>. People pull as they like.</summary>
    public (float Phase, float Steps)[] Surge { get; } = new (float, float)[Teams.Sides];

    /// <summary>Where the knot is: -1 when Red and Gold have pulled it over their line, 1 when Blue and Green have.</summary>
    public float Knot { get; private set; }

    /// <summary>How hard each side pulls just now, in taps a second for each person.</summary>
    public float[] Pull { get; } = new float[Teams.Sides];

    /// <summary>The side that won, 2 for a draw, and -1 while the round is on.</summary>
    public int Winner { get; private set; } = -1;

    public Kind Kind => Kind.Rope;

    public int Length => 30 * Show.Rate;

    public bool IsOver => Winner >= 0;

    public void Step(Show show, int at)
    {
        var (taps, awake) = (new int[Teams.Sides], new int[Teams.Sides]);

        foreach (var animal in show.Herd.All)
        {
            var fresh = animal.Taps - animal.TapsSeen;
            animal.TapsSeen = animal.Taps;

            if (!show.IsAwake(animal))
            {
                continue;
            }

            var side = Teams.SideOf(animal.Team);
            taps[side] += fresh;
            awake[side]++;
            animal.Played++;
        }

        var rate = new float[Teams.Sides];

        for (var side = 0; side < Teams.Sides; side++)
        {
            rate[side] = awake[side] == 0 ? 0 : (float)taps[side] / awake[side];
            Pull[side] += (rate[side] * Show.Rate - Pull[side]) * 0.12f;
        }

        Knot = Math.Clamp(Knot + Give * (rate[1] - rate[0]), -1f, 1f);
        var ahead = Knot > 0 ? 1 : 0;

        if (Math.Abs(Knot) > 0.15f && ahead != _lead)
        {
            _lead = ahead;

            if (at > 2 * Show.Rate)
            {
                show.News.Add(new News(What.RopeLead, ahead));
            }
        }

        if (Math.Abs(Knot) > 0.7f && !_wasNear[ahead])
        {
            _wasNear[ahead] = true;
            show.News.Add(new News(What.RopeNear, ahead));
        }

        if (Math.Abs(Knot) >= 1f)
        {
            Winner = ahead;
        }

        _ended = at + 1;
    }

    public void Hear(Show show, Animal animal, ReadOnlySpan<byte> beats)
    {
    }

    public void Score(Show show)
    {
        if (Winner < 0)
        {
            Winner = Knot > 0.05f ? 1 : Knot < -0.05f ? 0 : 2;
        }

        var (taps, played) = (new int[Teams.Count], new int[Teams.Count]);

        foreach (var animal in show.Herd.All)
        {
            taps[animal.Team] += animal.Taps;
            played[animal.Team] += animal.Played;

            if (animal.Played > 0)
            {
                animal.Gained = Math.Min(40, animal.Taps / 4) + (Teams.SideOf(animal.Team) == Winner ? 10 : 0);
            }
        }

        // Taps for each step that each of the team's animals was awake, so a small team is measured like a big one
        var effort = taps.Select((t, team) => played[team] == 0 ? 0f : (float)t / played[team]).ToArray();
        var best = effort.Max();

        for (var team = 0; team < Teams.Count; team++)
        {
            var forSide = Winner == 2 ? 40 : Teams.SideOf(team) == Winner ? 70 : (int)MathF.Round(20 * (1 - Math.Abs(Knot)));
            show.Gained[team] = played[team] == 0 ? 0 : forSide + (best <= 0 ? 0 : (int)MathF.Round(30 * effort[team] / best));
        }

        show.News.Add(Winner == 2 ? new News(What.RopeDraw) : new News(What.RopeWon, Winner, Math.Max(1, _ended / Show.Rate)));
    }

    public void Write(Packer to)
    {
        to.Short((int)MathF.Round(Knot * 10000));
        to.Byte((int)Math.Min(255, MathF.Round(Pull[0] * 10)));
        to.Byte((int)Math.Min(255, MathF.Round(Pull[1] * 10)));
        to.Byte(Winner < 0 ? 255 : Winner);
    }
}

/// <summary>Everybody taps on the beat. In the middle the drum stops, and the herd has to keep the beat by itself.</summary>
public sealed class Beat : IRound
{
    /// <summary>Steps from one beat to the next: 100 beats a minute.</summary>
    public const int Period = 12;

    public const int Count = 58;

    /// <summary>The beats that count. The ones before are for finding the beat.</summary>
    public const int From = 4;
    public const int Until = 56;

    /// <summary>The beats that nobody hears or sees.</summary>
    public const int DarkFrom = 24;
    public const int DarkUntil = 40;

    /// <summary>A tap counts when it is this close to the beat, in milliseconds.</summary>
    public const int Window = 100;

    /// <summary>Steps after a beat until it is counted, so that taps on a slow connection are there.</summary>
    public const int Settle = 20;

    private readonly int[] _on = new int[Count];
    private readonly int[,] _teamOn = new int[Teams.Count, Count];
    private readonly int[] _teamOnSum = new int[Teams.Count];
    private readonly int[] _teamAwakeSum = new int[Teams.Count];
    private int _onSum;
    private int _awakeSum;
    private int _darkOn;
    private int _darkAwake;

    /// <summary>The next beat to be counted.</summary>
    public int Settled { get; private set; } = From;

    /// <summary>Per cent of the herd that was on the beat that was counted last.</summary>
    public int Last { get; private set; }

    /// <summary>Per cent of the herd on the beat, over all beats counted so far.</summary>
    public int Mean => Share(_onSum, _awakeSum);

    public Kind Kind => Kind.Beat;

    public int Length => Count * Period;

    public bool IsOver => false;

    public int TeamMean(int team) => Share(_teamOnSum[team], _teamAwakeSum[team]);

    public void Step(Show show, int at)
    {
        if (at == DarkFrom * Period - 2 * Show.Rate)
        {
            show.News.Add(new News(What.BeatDark));
        }

        while (Settled < Until && at >= Settled * Period + Settle)
        {
            var awake = new int[Teams.Count];

            foreach (var animal in show.Herd.All)
            {
                if (show.IsAwake(animal))
                {
                    awake[animal.Team]++;
                    animal.Played++;
                }
            }

            var all = awake.Sum();
            Last = Share(_on[Settled], all);
            _onSum += Math.Min(_on[Settled], all);
            _awakeSum += all;

            for (var team = 0; team < Teams.Count; team++)
            {
                _teamOnSum[team] += Math.Min(_teamOn[team, Settled], awake[team]);
                _teamAwakeSum[team] += awake[team];
            }

            if (Settled is >= DarkFrom and < DarkUntil)
            {
                _darkOn += Math.Min(_on[Settled], all);
                _darkAwake += all;
            }

            Settled++;

            if (Settled == DarkFrom - 6)
            {
                show.News.Add(new News(What.BeatTogether, Mean));
            }
            else if (Settled == DarkUntil)
            {
                show.News.Add(new News(What.BeatBack, Share(_darkOn, _darkAwake)));
            }
        }
    }

    public void Hear(Show show, Animal animal, ReadOnlySpan<byte> beats)
    {
        var at = show.At - 1;

        for (var i = 0; i + 1 < beats.Length; i += 2)
        {
            int beat = beats[i];
            var off = (sbyte)beats[i + 1] * 2;

            // One tap for each beat, for a beat that is on now, and never for one that has been counted
            if (beat < From || beat >= Until || beat <= animal.LastBeat || beat < Settled || Math.Abs(at - beat * Period) > Period + 8)
            {
                continue;
            }

            animal.LastBeat = beat;

            if (Math.Abs(off) <= Window)
            {
                _on[beat]++;
                _teamOn[animal.Team, beat]++;
                animal.OnBeats++;
            }
        }
    }

    public void Score(Show show)
    {
        var best = 0;

        for (var team = 0; team < Teams.Count; team++)
        {
            show.Gained[team] = TeamMean(team);
            best = show.Gained[team] > show.Gained[best] ? team : best;
        }

        foreach (var animal in show.Herd.All)
        {
            if (animal.Played > 0)
            {
                animal.Gained = Math.Min(Until - From, animal.OnBeats);
            }
        }

        show.News.Add(new News(What.BeatDone, Mean, best));
    }

    public void Write(Packer to)
    {
        to.Byte(Last);
        to.Byte(Mean);
        to.Byte(Settled);

        for (var team = 0; team < Teams.Count; team++)
        {
            to.Byte(TeamMean(team));
        }
    }

    private static int Share(int on, int of) => of == 0 ? 0 : Math.Min(100, (int)MathF.Round(100f * on / of));
}

/// <summary>Every phone shows its team's colour. A team is complete when most of its people hold their phones at the same time for two seconds.</summary>
public sealed class Muster : IRound
{
    /// <summary>The share of a team that has to hold.</summary>
    public const float Share = 0.7f;

    /// <summary>For how many steps.</summary>
    public const int Hold = 2 * Show.Rate;

    public static readonly int[] Prizes = [100, 75, 55, 40];

    private int _complete;
    private bool _isOver;

    /// <summary>Per cent of each team that holds now.</summary>
    public int[] Held { get; } = new int[Teams.Count];

    /// <summary>The most that held at once.</summary>
    public int[] Best { get; } = new int[Teams.Count];

    /// <summary>Steps for which enough of the team have held.</summary>
    public int[] Kept { get; } = new int[Teams.Count];

    /// <summary>1 for the team that was complete first, and 0 for a team that isn't yet.</summary>
    public int[] Place { get; } = new int[Teams.Count];

    public Kind Kind => Kind.Muster;

    public int Length => 30 * Show.Rate;

    public bool IsOver => _isOver;

    public void Step(Show show, int at)
    {
        var (awake, holding) = (new int[Teams.Count], new int[Teams.Count]);

        foreach (var animal in show.Herd.All)
        {
            if (!show.IsAwake(animal))
            {
                continue;
            }

            awake[animal.Team]++;
            animal.Played++;

            if (animal.Hold)
            {
                holding[animal.Team]++;
                animal.HeldTicks += Place[animal.Team] == 0 ? 1 : 0;
            }
        }

        var isWaiting = false;

        for (var team = 0; team < Teams.Count; team++)
        {
            if (awake[team] == 0)
            {
                Held[team] = 0;
                continue;
            }

            var share = (float)holding[team] / awake[team];
            Held[team] = (int)(100 * share);
            Best[team] = Math.Max(Best[team], Held[team]);

            if (Place[team] > 0)
            {
                continue;
            }

            Kept[team] = share >= Share ? Kept[team] + 1 : Math.Max(0, Kept[team] - 2);

            if (Kept[team] < Hold)
            {
                isWaiting = true;
                continue;
            }

            Place[team] = ++_complete;

            foreach (var animal in show.Herd.All)
            {
                animal.WasIn |= animal.Team == team && animal.Hold && show.IsAwake(animal);
            }

            show.News.Add(new News(What.MusterLocked, team, Place[team], Math.Max(1, (at + 1) / Show.Rate)));
        }

        _isOver = !isWaiting && awake.Any(a => a > 0);
    }

    public void Hear(Show show, Animal animal, ReadOnlySpan<byte> beats)
    {
    }

    public void Score(Show show)
    {
        var played = new int[Teams.Count];

        foreach (var animal in show.Herd.All)
        {
            if (animal.Played > 0)
            {
                played[animal.Team]++;
                animal.Gained = Math.Min(20, animal.HeldTicks / Show.Rate) + (animal.WasIn ? 20 : 0);
            }
        }

        for (var team = 0; team < Teams.Count; team++)
        {
            show.Gained[team] = played[team] == 0 ? 0 : Place[team] > 0 ? Prizes[Place[team] - 1] : (int)MathF.Round(30 * Best[team] / 100f);
        }

        show.News.Add(new News(What.MusterDone, _complete));
    }

    public void Write(Packer to)
    {
        for (var team = 0; team < Teams.Count; team++)
        {
            to.Byte(Held[team]);
            to.Byte(100 * Math.Min(Kept[team], Hold) / Hold);
            to.Byte(Place[team]);
        }
    }
}
