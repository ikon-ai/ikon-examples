public enum BossMode
{
    /// <summary>He admires himself until somebody hits his hair.</summary>
    Preens = 0,
    Rests = 1,
    Attacks = 2,
    Taunts = 3,

    /// <summary>Out of breath and posing, and everything hurts him twice.</summary>
    Poses = 4,
    Beaten = 5,
    Gloats = 6,
}

public enum HappeningKind
{
    /// <summary>Something thrown hit him. Power is the damage.</summary>
    Splat = 0,

    /// <summary>Somebody is flung away.</summary>
    Flung = 1,

    /// <summary>Somebody slipped away in the last moment.</summary>
    Close = 2,

    /// <summary>Seat helped Other up.</summary>
    Helped = 3,

    /// <summary>A yank at his hair, in a leap.</summary>
    Yank = 4,

    /// <summary>The mirror sent something back.</summary>
    Returned = 5,
    PillarBroke = 6,

    /// <summary>He changes his ways, and says why.</summary>
    Learned = 7,
    Began = 8,
    Won = 9,
    Lost = 10,
}

public sealed record Happening(int Id, HappeningKind Kind, int Step, int Seat = -1, int Other = -1, double Power = 0, Habit? Habit = null);

/// <summary>Something in the air on its way to him.</summary>
/// <param name="Pillar">The pillar that stops it, or -1.</param>
public sealed record Thrown(int Id, int Seat, int Start, int Land, double X, double Y, double Z, double Power, bool IsFar, int Pillar);

/// <summary>
/// The fight, decided here 60 steps a second: where everybody is, what the boss does, and who is hit. It reads no clock, so the
/// computer fighters can try a form out in no time.
/// </summary>
public sealed class Fight(Plan plan, int seed)
{
    public const int Most = 16;

    private const int ThrowEvery = 25;
    private const double ThrowSpeed = 34;
    private const double HealthForOne = 2400;
    private const double HealthForMore = 1;

    // In a group only this many falls of one person count, so that one beginner can't lose the fight for everybody
    private const int MostFallsOfOne = 3;

    private const int PoseSteps = 200;
    private const int TauntSteps = 240;
    private const int RestSteps = 34;
    private const int PillarHealth = 3;
    private const int AllPillars = 7;
    private const double HelpReach = 2.3;

    // The first steps of a tumble, in which nobody can be helped yet
    private const int Tumbling = 30;

    private readonly Random _luck = new(seed);
    private readonly List<Fighter> _fighters = [];
    private readonly List<Attack> _attacks = [];
    private readonly List<Thrown> _thrown = [];
    private readonly List<Happening> _happenings = [];
    private readonly HashSet<string> _answered = [];
    private readonly int[] _pillars = [PillarHealth, PillarHealth, PillarHealth];

    private int _nextId = 1;
    private int _move;
    private int _moves;
    private int _until;
    private int _phase;
    private Move? _answer;
    private int _sinceLearned;

    public Plan Plan { get; private set; } = plan;
    public int Step { get; private set; }
    public BossMode Mode { get; private set; } = BossMode.Preens;

    /// <summary>The step when he began what he does now.</summary>
    public int ModeAt { get; private set; }

    public double X { get; private set; }
    public double Z { get; private set; }

    /// <summary>The way he looks.</summary>
    public double Facing { get; private set; }

    public double Health { get; private set; } = 1;
    public double MaxHealth { get; private set; } = 1;

    /// <summary>Falls in this round that nobody helped with.</summary>
    public int Falls { get; private set; }

    /// <summary>-3 furious to 3 flattered. It changes how long he poses and how fast he is, and nothing else.</summary>
    public int Mood { get; set; }

    /// <summary>He has promised to begin slowly.</summary>
    public bool IsGentle { get; set; }

    /// <summary>He has promised to leave the pillars alone.</summary>
    public bool SparesPillars { get; set; }

    /// <summary>The share of his ordinary health that he has. It gets smaller after each round he wins, so that everybody can beat him in the end.</summary>
    public double Ease { get; set; } = 1;

    public IReadOnlyList<Fighter> Fighters => _fighters;
    public IReadOnlyList<Attack> Attacks => _attacks;
    public IReadOnlyList<Thrown> InTheAir => _thrown;

    /// <summary>What happened in the last second.</summary>
    public IReadOnlyList<Happening> Happenings => _happenings;

    public bool IsOn => Mode is not (BossMode.Preens or BossMode.Beaten or BossMode.Gloats);

    /// <summary>He says what he has learned, and the fight can't begin yet.</summary>
    public bool IsSpeaking { get; set; }

    /// <summary>The seat of the person he looks at between two fights, or -1 for whoever is near.</summary>
    public int SpeaksTo { get; set; } = -1;

    /// <summary>A bit for each pillar that stands.</summary>
    public int Pillars { get; private set; } = AllPillars;

    public int MostFalls { get; private set; } = FallsFor(1);

    /// <summary>Steps since the fight began.</summary>
    public int Length { get; private set; }

    public static int FallsFor(int people) => 4 + Math.Max(1, people);

    public Fighter? Of(int seat) => _fighters.FirstOrDefault(f => f.Seat == seat);

    /// <returns>The new fighter, or null when the arena is full.</returns>
    public Fighter? Join(string id, string name)
    {
        var seat = Enumerable.Range(0, Most).FirstOrDefault(s => Of(s) == null, -1);

        if (seat < 0)
        {
            return null;
        }

        var fighter = new Fighter(seat, id, name) { SafeUntil = Step + 90 };
        // Everybody comes in on the side that he looks at when he preens, side by side
        var angle = 0.55 + (seat % 2 == 0 ? 1 : -1) * ((seat + 1) / 2) * 0.17;
        (fighter.Body.X, fighter.Body.Z) = (Math.Sin(angle) * 16.8, Math.Cos(angle) * 16.8);
        _fighters.Add(fighter);
        Scale();
        return fighter;
    }

    public void Leave(int seat)
    {
        _fighters.RemoveAll(f => f.Seat == seat);
        Scale();
    }

    public void SetAway(Fighter fighter, bool isAway)
    {
        if (fighter.IsAway != isAway)
        {
            fighter.IsAway = isAway;
            Scale();
        }
    }

    /// <summary>He comes back, in the same form or another, and waits for the first throw.</summary>
    public void Prepare(Plan plan)
    {
        Plan = plan;
        (X, Z, Facing) = (0, 0, 0.55);
        (Falls, _move, _moves, _phase, _answer, Length) = (0, 0, 0, 0, null, 0);
        (Mood, IsGentle, SparesPillars) = (0, false, false);
        _attacks.Clear();
        _thrown.Clear();
        _answered.Clear();
        Array.Fill(_pillars, PillarHealth);
        Pillars = AllPillars;

        foreach (var fighter in _fighters)
        {
            (fighter.Damage, fighter.Falls, fighter.Helps, fighter.Charge, fighter.Tally) = (0, 0, 0, 0, new Tally());
        }

        Scale();
        Health = MaxHealth;
        Become(BossMode.Preens);
    }

    public void Advance()
    {
        Step++;
        if (_happenings.Count > 0)
        {
            _happenings.RemoveAll(h => Step - h.Step > Mover.Rate);
        }

        if (IsOn)
        {
            Length++;
        }

        foreach (var fighter in _fighters)
        {
            Act(fighter);
        }

        Land();

        if (!IsOn)
        {
            if (Mode == BossMode.Preens)
            {
                Face(Of(SpeaksTo) ?? Nearest(X, Z));
            }

            return;
        }

        Help();
        Think();

        foreach (var attack in _attacks)
        {
            Follow(attack);
            Strike(attack);
        }

        _attacks.RemoveAll(a => Kit.IsOver(a, Step));

        if (Falls >= MostFalls)
        {
            End(BossMode.Gloats, HappeningKind.Lost);
        }
    }

    private void Act(Fighter f)
    {
        var body = f.Body;
        var (wasMode, wasDown) = (body.Stance, f.IsDown);

        if (f.Hands.Has(Buttons.Special) && f.Charge >= 1 && body.Stance is Stance.Free or Stance.Bounce && IsOn)
        {
            var far = Math.Max(0.1, Mover.Far(body.X - X, body.Z - Z));
            (body.Dx, body.Dz) = ((body.X - X) / far, (body.Z - Z) / far);
            (body.Stance, body.T, f.Charge) = (Stance.Leap, 0, 0);
        }

        Mover.Move(body, f.Hands, X, Z, Pillars);

        if (body.Stance == Stance.Dodge && wasMode != Stance.Dodge)
        {
            CountDodge(f);
        }

        if (wasDown && !f.IsDown && IsOn)
        {
            // Nobody came to help
            f.Falls++;

            if (f.Falls <= MostFallsOfOne || _fighters.Count(one => one.IsIn) == 1)
            {
                Falls++;
            }

            f.SafeUntil = Step + 60;
        }

        // Three yanks at the hair while the fighter hangs on to it
        if (body.Stance == Stance.Leap && body.T > Mover.JumpSteps && (body.T - Mover.JumpSteps) % 22 == 11 && body.T < Mover.LeapSteps && IsOn)
        {
            Hurt(f, 46);
            Happen(new Happening(0, HappeningKind.Yank, Step, f.Seat));
        }

        if (f.Hands.Has(Buttons.Throw) && Step >= f.NextThrow && body.Stance is Stance.Free or Stance.Bounce or Stance.Dodge && Mode is not (BossMode.Beaten or BossMode.Gloats))
        {
            Throw(f);
        }
    }

    private void Throw(Fighter f)
    {
        var (b, far) = (f.Body, Mover.Far(f.Body.X - X, f.Body.Z - Z));
        f.NextThrow = Step + ThrowEvery;
        var isHigh = b.Stance == Stance.Bounce && b.Y > 1;
        var pillar = b.Y > 6 ? -1 : Kit.PillarBetween(b.X, b.Z, X, Z, 0.1, Pillars);
        var way = pillar >= 0 ? Mover.Far(b.X - Mover.Pillars[pillar].X, b.Z - Mover.Pillars[pillar].Z) : far - 2;
        var power = (far < 9.5 ? 13 : far > Kit.FarAway ? 9.5 : 11.5) * (isHigh ? 2 : 1);
        _thrown.Add(new Thrown(NextId(), f.Seat, Step, Step + Math.Max(8, (int)(way / ThrowSpeed * Mover.Rate)), b.X, b.Y, b.Z, power, far > Kit.FarAway, pillar));

        if (IsOn)
        {
            f.Tally.Throws++;
            f.Tally.FarThrows += far > Kit.FarAway ? 1 : 0;
            f.Tally.CloseThrows += far < 9.5 ? 1 : 0;
        }
    }

    private void Land()
    {
        if (_thrown.Count == 0)
        {
            return;
        }

        foreach (var thrown in _thrown.Where(t => t.Land <= Step && t.Pillar < 0).ToList())
        {
            if (Of(thrown.Seat) is not { } f || Mode is BossMode.Beaten or BossMode.Gloats)
            {
                continue;
            }

            if (!IsOn && IsSpeaking)
            {
                Happen(new Happening(0, HappeningKind.Splat, Step, f.Seat, Power: thrown.Power));
                continue;
            }

            if (!IsOn)
            {
                Begin(f);
            }

            if (thrown.IsFar && _attacks.Any(a => a.Kind == AttackKind.Mirror && Step >= a.StrikesAt))
            {
                Happen(new Happening(0, HappeningKind.Returned, Step, f.Seat));

                // One at a time is enough to learn from
                if (_attacks.Any(a => a.Kind == AttackKind.Return && a.Target == f.Seat))
                {
                    continue;
                }

                _attacks.Add(new Attack { Id = NextId(), Kind = AttackKind.Return, Start = Step, Warn = Kit.WarnSteps(AttackKind.Return), X = f.Body.X, Z = f.Body.Z, FromX = X, FromZ = Z, IsLocked = true, Target = f.Seat });
                continue;
            }

            f.Charge = Math.Min(1, f.Charge + thrown.Power * 0.0028);
            var power = Hurt(f, thrown.Power);
            Happen(new Happening(0, HappeningKind.Splat, Step, f.Seat, Power: power));
        }

        _thrown.RemoveAll(t => t.Land <= Step);
    }

    private double Hurt(Fighter f, double power)
    {
        power *= Mode == BossMode.Poses ? 2 : 1;
        f.Damage += power;
        Health = Math.Max(0, Health - power);

        if (Health <= 0)
        {
            End(BossMode.Beaten, HappeningKind.Won, f.Seat);
        }

        return power;
    }

    private void Begin(Fighter first)
    {
        Length = 0;
        Happen(new Happening(0, HappeningKind.Began, Step, first.Seat));
        _until = Step + 120;
        Become(BossMode.Taunts);
    }

    private void End(BossMode mode, HappeningKind kind, int seat = -1)
    {
        _attacks.Clear();
        _thrown.Clear();
        Become(mode);
        Happen(new Happening(0, kind, Step, seat));
    }

    private void Help()
    {
        foreach (var down in _fighters.Where(f => f.IsDown && f.Body.T > Tumbling && f.IsIn))
        {
            var helper = _fighters.FirstOrDefault(f => f != down && f.IsIn && f.Body.Stance is Stance.Free or Stance.Dodge && Mover.Far(f.Body.X - down.Body.X, f.Body.Z - down.Body.Z) < HelpReach);

            if (helper == null)
            {
                continue;
            }

            (down.Body.Stance, down.Body.Y, down.Body.Vy, down.SafeUntil) = (Stance.Free, 0, 0, Step + 50);
            helper.Helps++;
            helper.Charge = Math.Min(1, helper.Charge + 0.25);
            helper.Tally.Helps[down.Name] = helper.Tally.Helps.GetValueOrDefault(down.Name) + 1;
            Happen(new Happening(0, HappeningKind.Helped, Step, helper.Seat, down.Seat));
        }
    }

    private void CountDodge(Fighter f)
    {
        // Only a dodge that answers an attack says something about a person
        if (!IsOn || !_attacks.Any(a => a.Kind != AttackKind.Mirror && Step > a.StrikesAt - 75))
        {
            return;
        }

        switch (Tally.SideOf(f.Body.X, f.Body.Z, f.Body.Dx, f.Body.Dz, X, Z))
        {
            case Side.Left:
                f.Tally.Left++;
                break;

            case Side.Right:
                f.Tally.Right++;
                break;

            case Side.Back:
                f.Tally.Back++;
                break;

            default:
                f.Tally.In++;
                break;
        }
    }

    // ---------- what he does ----------

    private double Hurry => Plan.Pace * (1 + 0.03 * Math.Min(0, Mood)) * (_phase == 2 ? 0.92 : 1) * (IsGentle && _moves < Plan.Moves.Count ? 1.25 : 1);

    private void Face(Fighter? fighter)
    {
        if (fighter != null)
        {
            Facing += Math.Clamp(Kit.Turn(Facing, Math.Atan2(fighter.Body.X - X, fighter.Body.Z - Z)), -0.05, 0.05);
        }
    }

    private void Think()
    {
        // After a jump he waddles back to the middle
        if (Mode is BossMode.Rests or BossMode.Taunts or BossMode.Poses && Mover.Far(X, Z) is > 0.05 and var far)
        {
            var walk = Math.Min(far, 5.0 / Mover.Rate) / far;
            (X, Z) = (X - X * walk, Z - Z * walk);
        }

        if (Mode is BossMode.Rests or BossMode.Taunts)
        {
            Face(Nearest(X, Z));
        }

        if (Step < _until || !_fighters.Any(f => f.IsIn))
        {
            return;
        }

        switch (Mode)
        {
            case BossMode.Attacks when _moves % Plan.Moves.Count == 0:
                _until = Step + (int)(PoseSteps * (1 + 0.12 * Math.Max(0, Mood)));
                Become(BossMode.Poses);
                break;

            case BossMode.Attacks:
                _until = Step + (int)(RestSteps * Hurry);
                Become(BossMode.Rests);
                break;

            case BossMode.Rests or BossMode.Taunts or BossMode.Poses when IsTimeToLearn():
                Learn();
                break;

            default:
                Attack();
                break;
        }
    }

    // At two thirds and at one third of his health he stops and does something about what he has seen
    private bool IsTimeToLearn() => _phase < 2 && Health < MaxHealth * (2 - _phase) / 3;

    private void Learn()
    {
        _phase++;
        var habits = Habits.Find([.. _fighters.Where(f => f.IsIn).Select(f => (f.Name, f.Tally))]);
        var habit = habits.FirstOrDefault(h => !_answered.Contains($"{h.Kind} {h.Name}") && Answers.To(h).Count > 0);

        if (habit != null)
        {
            _answered.Add($"{habit.Kind} {habit.Name}");
            _answer = Answers.To(habit)[0];
            _sinceLearned = 0;
        }

        Happen(new Happening(0, HappeningKind.Learned, Step, Habit: habit, Seat: _fighters.FirstOrDefault(f => f.Name == habit?.Name)?.Seat ?? -1));
        _until = Step + TauntSteps;
        Become(BossMode.Taunts);
    }

    private void Attack()
    {
        // Right after he has learned something he shows it, and then with every third
        var move = _answer != null && _sinceLearned++ % 3 == 0 ? _answer : Plan.Moves[_move++ % Plan.Moves.Count];
        _moves++;
        var target = Choose(move);

        if (target == null)
        {
            return;
        }

        var attack = new Attack { Id = NextId(), Kind = move.Kind, Side = move.Side, Start = Step, Warn = (int)(Kit.WarnSteps(move.Kind) * Hurry), Target = target.Seat, X = target.Body.X, Z = target.Body.Z, FromX = X, FromZ = Z };
        _attacks.Add(attack);
        _until = attack.StrikesAt + Kit.BusySteps(move.Kind, move.Side);
        Become(BossMode.Attacks);
    }

    private Fighter? Choose(Move move)
    {
        var there = _fighters.Where(f => f.IsIn && !f.IsDown).DefaultIfEmpty(_fighters.FirstOrDefault(f => f.IsIn)).OfType<Fighter>().ToList();

        if (there.Count == 0)
        {
            return null;
        }

        var pillars = Pillars;
        double Far(Fighter f) => Mover.Far(f.Body.X - X, f.Body.Z - Z);
        return move.Aim switch
        {
            Aim.Nearest => there.MinBy(Far),
            Aim.Farthest => there.MaxBy(Far),
            Aim.Leader => there.MaxBy(f => f.Damage),
            Aim.Hider => there.FirstOrDefault(f => Kit.IsBehindPillar(X, Z, f.Body.X, f.Body.Z, pillars)) ?? there.MaxBy(f => f.Tally.Hidden),
            Aim.Favourite => there.MaxBy(f => there.Sum(o => o.Tally.Helps.GetValueOrDefault(f.Name))),
            Aim.Dodger => there.MaxBy(f => ShareOf(f.Tally, move.Side)),
            _ => there[_luck.Next(there.Count)],
        };
    }

    private static double ShareOf(Tally t, Side side) => t.Dodges == 0 ? 0 : (double)(side switch { Side.Left => t.Left, Side.Right => t.Right, _ => t.Back }) / t.Dodges * Math.Min(1, t.Dodges / 4.0);

    /// <summary>An attack follows its target until it is locked. After that it can be read and escaped.</summary>
    private void Follow(Attack a)
    {
        if (a.IsLocked)
        {
            return;
        }

        if (Of(a.Target) is { IsDown: false } target)
        {
            (a.X, a.Z) = (target.Body.X, target.Body.Z);
        }

        if (a.Kind == AttackKind.Flop && Mover.Far(a.X, a.Z) is > 14 and var far)
        {
            (a.X, a.Z) = (a.X * 14 / far, a.Z * 14 / far);
        }

        (a.FromX, a.FromZ) = (X, Z);
        a.Angle = Math.Atan2(a.X - X, a.Z - Z);
        Facing += Math.Clamp(Kit.Turn(Facing, a.Angle), -0.09, 0.09);
        // Right of somebody who faces the boss
        var (right, down) = (Math.Cos(a.Angle), -Math.Sin(a.Angle));

        switch (a.Kind, a.Side)
        {
            case (AttackKind.Slap, Side.Left):
                (a.X2, a.Z2) = (a.X - right * Kit.SideStep, a.Z - down * Kit.SideStep);
                break;

            case (AttackKind.Slap, Side.Right):
                (a.X2, a.Z2) = (a.X + right * Kit.SideStep, a.Z + down * Kit.SideStep);
                break;

            case (AttackKind.Slap, Side.Back):
                (a.X2, a.Z2) = (a.X + Math.Sin(a.Angle) * Kit.SideStep, a.Z + Math.Cos(a.Angle) * Kit.SideStep);
                break;

            case (AttackKind.Slap, _):
                (a.X2, a.Z2) = (a.X, a.Z);
                break;

            case (AttackKind.Comb, _):
                var end = (X: X + Math.Sin(a.Angle) * Kit.CombLength, Z: Z + Math.Cos(a.Angle) * Kit.CombLength);
                a.X2 = Kit.PillarBetween(X, Z, end.X, end.Z, 0.9, Pillars) is >= 0 and var p ? Mover.Far(Mover.Pillars[p].X - X, Mover.Pillars[p].Z - Z) - 1.6 : 0;
                break;
        }

        a.IsLocked = Step >= a.StrikesAt - Kit.Lock;
    }

    private void Strike(Attack a)
    {
        var t = Step - a.StrikesAt;

        if (t < 0)
        {
            return;
        }

        var pillars = Pillars;

        if (t == 0 && a.Kind is not (AttackKind.Mirror or AttackKind.Return))
        {
            foreach (var f in _fighters.Where(f => f.IsIn && !f.IsDown))
            {
                f.Tally.Strikes++;
                f.Tally.Hidden += Kit.IsBehindPillar(X, Z, f.Body.X, f.Body.Z, pillars) ? 1 : 0;
            }

            WearPillars(a);

            if (a.Kind == AttackKind.Flop)
            {
                (X, Z) = (a.X, a.Z);
            }
        }

        foreach (var f in _fighters.Where(f => f.IsIn && !f.IsDown && f.Body.Stance != Stance.Leap && Step >= f.SafeUntil && !a.Hit.Contains(f.Seat)))
        {
            if (!Kit.Strikes(a, Step, f.Body.X, f.Body.Y, f.Body.Z, pillars))
            {
                continue;
            }

            if (f.Body.IsSlipping)
            {
                if (a.Missed.Add(f.Seat))
                {
                    f.Charge = Math.Min(1, f.Charge + 0.16);
                    Happen(new Happening(0, HappeningKind.Close, Step, f.Seat));
                }

                continue;
            }

            Fling(f, a);
        }
    }

    private void Fling(Fighter f, Attack a)
    {
        a.Hit.Add(f.Seat);
        f.Tally.Struck[a.Kind] = f.Tally.Struck.GetValueOrDefault(a.Kind) + 1;
        var b = f.Body;
        var far = Mover.Far(b.X - X, b.Z - Z) is > 0.1 and var d ? d : 1;
        var (ox, oz) = ((b.X - X) / far, (b.Z - Z) / far);
        // Off to a side as well, so that nobody lands where they stood
        var aside = _luck.NextDouble() * 1.2 - 0.6;
        (b.Stance, b.T, b.Vx, b.Vy, b.Vz) = (Stance.Flung, 0, (ox - oz * aside) * 12, 12.5, (oz + ox * aside) * 12);
        Happen(new Happening(0, HappeningKind.Flung, Step, f.Seat, (int)a.Kind));
    }

    private void WearPillars(Attack a)
    {
        if (SparesPillars)
        {
            return;
        }

        var hit = a.Kind switch
        {
            AttackKind.Comb => Enumerable.Range(0, 3).FirstOrDefault(i => a.X2 > 0 && _pillars[i] > 0 && Math.Abs(Kit.Turn(a.Angle, Math.Atan2(Mover.Pillars[i].X - X, Mover.Pillars[i].Z - Z))) < 0.24, -1),
            AttackKind.Flop => Enumerable.Range(0, 3).FirstOrDefault(i => _pillars[i] > 0 && Mover.Far(Mover.Pillars[i].X - a.X, Mover.Pillars[i].Z - a.Z) < Kit.FlopRadius, -1),
            _ => -1,
        };

        if (hit < 0)
        {
            return;
        }

        _pillars[hit] -= a.Kind == AttackKind.Flop ? PillarHealth : 1;

        if (_pillars[hit] <= 0)
        {
            Pillars &= ~(1 << hit);
            Happen(new Happening(0, HappeningKind.PillarBroke, Step, Other: hit));
        }
    }

    // ---------- small things ----------

    private Fighter? Nearest(double x, double z) => _fighters.Where(f => f.IsIn).MinBy(f => Mover.Far(f.Body.X - x, f.Body.Z - z));

    private void Become(BossMode mode)
    {
        Mode = mode;
        ModeAt = Step;
    }

    /// <summary>More people make him bigger, in the middle of a fight too. How far they have come stays the same.</summary>
    private void Scale()
    {
        var share = Health / MaxHealth;
        MostFalls = FallsFor(_fighters.Count(f => f.IsIn));
        MaxHealth = Math.Round(HealthForOne * Plan.Toughness * Ease * (1 + HealthForMore * (Math.Max(1, _fighters.Count(f => f.IsIn)) - 1)));
        Health = share * MaxHealth;
    }

    private int NextId() => _nextId = _nextId % 30000 + 1;

    private void Happen(Happening happening) => _happenings.Add(happening with { Id = NextId() });
}
