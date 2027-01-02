public enum Phase
{
    /// <summary>The two walk in and are announced.</summary>
    Entrance,
    Fight,
    /// <summary>Somebody sits, or the bell has rung.</summary>
    RoundOver,
    /// <summary>The fighters sit in their corners and the coaches talk to them.</summary>
    Corner,
    Over,
}

public enum Happened
{
    Bell, Windup, Hit, Clash, Blocked, Evaded, Missed, Splat, Behind, Ropes, Dizzy, RoundEnd, BoutEnd, Tired, Obeyed, Refused, Sulked, Moved, Waited,
}

/// <param name="Who">0 for the blue corner, 1 for the red one.</param>
/// <param name="Power">How hard, 0 to 1 and a little more.</param>
/// <param name="ByCommand">The coach asked for it.</param>
public sealed record Event(Happened What, double Time, int Who, Move Move = Move.Stand, double Power = 0, bool ByCommand = false);

/// <summary>
/// A bout between two fighters: up to three rounds, and who wins two of them wins it. It has no clock and no random source of its own, so a test can run
/// thousands in a second.
/// </summary>
public sealed class Bout
{
    public const double StepSeconds = 1.0 / 30;
    public const double RoundSeconds = 55;
    public const double CornerSeconds = 20;

    /// <summary>However much a coach has to say, the other one doesn't wait longer than this.</summary>
    public const double LongestCorner = 70;
    public const double EntranceSeconds = 4.2;
    public const double RoundOverSeconds = 4.6;
    public const int RoundsToWin = 2;

    /// <summary>How far from the middle a fighter can stand before the ropes push back.</summary>
    public const double Half = 3.1;

    /// <summary>How near the two can stand to each other.</summary>
    public const double Touch = 1.75;

    // The bout runs in slow motion while a coach is in the middle of a word and a blow is about to land: "the world holds its breath"
    private const double HeldBreathSpeed = 0.28;
    private const double LongestHeldBreath = 0.75;
    private const double BlowIsNear = 0.4;

    private const double RopesRest = 0.4;

    private readonly Random _random;
    private readonly Mind[] _minds;
    private readonly double[] _speaking = [0, 0];
    private readonly double[] _ropesAt = [-9, -9];
    private double _held;
    private double _cornerSince;
    private double _lastTrouble;

    public Bout(Wrestler blue, Wrestler red, Random random)
    {
        _random = random;
        Fighters = [blue, red];
        _minds = [new Mind(random), new Mind(random)];
        Place();
    }

    public Wrestler[] Fighters { get; }

    public Phase Phase { get; private set; } = Phase.Entrance;

    /// <summary>Seconds since the bout began. This clock runs slower while the world holds its breath (see Pace).</summary>
    public double Time { get; private set; }

    /// <summary>When this phase ends, on the clock of Time.</summary>
    public double PhaseEnds { get; private set; } = EntranceSeconds;

    public int Round { get; private set; } = 1;

    public int[] Rounds { get; } = [0, 0];

    /// <summary>Who won the round that is just over, or the bout.</summary>
    public int Winner { get; private set; } = -1;

    /// <summary>How fast time runs: 1, or less while the world holds its breath.</summary>
    public double Pace { get; private set; } = 1;

    /// <summary>Moves that worked, answers that were right and falls, for each fighter.</summary>
    public Tally[] Tallies { get; } = [new(), new()];

    public Mind MindOf(int who) => _minds[who];

    public double Left => Math.Max(0, PhaseEnds - Time);

    public double Distance => Math.Sqrt(Math.Pow(Fighters[1].X - Fighters[0].X, 2) + Math.Pow(Fighters[1].Z - Fighters[0].Z, 2));

    /// <summary>A coach has begun a word that nobody has understood yet, for this many seconds. 0 when they are quiet or the word is there.</summary>
    public void Speaks(int who, double seconds) => _speaking[who] = seconds;

    /// <summary>Goes on by one step of real time.</summary>
    public IReadOnlyList<Event> Step()
    {
        var events = new List<Event>();
        Pace = 1;

        if (Phase == Phase.Fight && IsBlowNear() && _held < LongestHeldBreath && (_speaking[0] > 0 || _speaking[1] > 0))
        {
            Pace = HeldBreathSpeed;
            _held += StepSeconds;
        }
        else if (Phase == Phase.Fight && !IsBlowNear())
        {
            _held = 0;
        }

        var dt = StepSeconds * Pace;
        Time += dt;

        if (Phase == Phase.Fight)
        {
            Fight(dt, events);
        }

        if (Time >= PhaseEnds)
        {
            GoOn(events);
        }

        return events;
    }

    /// <summary>Ends the talk in the corner early.</summary>
    public void Skip()
    {
        if (Phase == Phase.Corner)
        {
            PhaseEnds = Math.Min(PhaseEnds, Time + 0.5);

            // Whoever rings the bell has said enough
            _cornerSince = double.MinValue;
        }
    }

    /// <summary>Gives the talk in the corner at least this many seconds more, because somebody is still speaking.</summary>
    public void Extend(double seconds)
    {
        if (Phase == Phase.Corner)
        {
            PhaseEnds = Math.Max(PhaseEnds, Math.Min(Time + seconds, _cornerSince + LongestCorner));
        }
    }

    /// <summary>A fighter does something now, if they can. What they can't do yet is tried again for a moment (see Mind).</summary>
    public bool Start(int who, Move move, Command? by, List<Event>? events = null, double hurry = 1)
    {
        var (me, you) = (Fighters[who], Fighters[1 - who]);

        if (Phase != Phase.Fight || !me.CanAct(Time) || (Moves.IsAttack(move) && me.Move == move))
        {
            return false;
        }

        var coiled = me.Coiled(Time);
        me.Do(move, Time, by, coiled > 0.35 ? hurry * 0.45 : hurry);

        if (Moves.IsAttack(move))
        {
            // The longer the fighter has waited for the coach's word, the harder the attack
            me.Force = 1 + Math.Min(1, coiled / 1.6) * 0.35;
            events?.Add(new Event(Happened.Windup, Time, who, move, me.Force - 1, by != null));
        }
        else
        {
            events?.Add(new Event(Happened.Moved, Time, who, move, 0, by != null));
        }

        if (move is Move.Dodge)
        {
            // To the side with more room
            var side = me.X * Math.Cos(me.Facing) - me.Z * Math.Sin(me.Facing) > 0 ? -1 : 1;
            (me.Aim, me.Vx, me.Vz) = ((side, 0), 0, 0);
        }
        else if (move is Move.Circle)
        {
            var side = _random.Next(2) == 0 ? -1 : 1;
            me.Aim = (Math.Abs(you.X) + Math.Abs(you.Z) > 3.2 ? Inside(me, you) : side, 0);
        }

        return true;
    }

    // The way round that stays in the ring
    private static double Inside(Wrestler me, Wrestler you)
    {
        var cross = (you.X - me.X) * -me.Z - (you.Z - me.Z) * -me.X;
        return cross >= 0 ? 1 : -1;
    }

    private bool IsBlowNear() => (_speaking[0] > 0 || _speaking[1] > 0) && Enumerable.Range(0, 2).Any(who =>
    {
        var me = Fighters[who];
        return Moves.Threats.Contains(me.Move) && !me.IsSpent && _speaking[1 - who] > 0 && me.Since + me.Windup - Time < BlowIsNear && !Moves.IsDefence(Fighters[1 - who].Move);
    });

    private void Place()
    {
        for (var who = 0; who < 2; who++)
        {
            var me = Fighters[who];
            (me.X, me.Z, me.Vx, me.Vz) = (who == 0 ? -1.75 : 1.75, who == 0 ? 0.5 : -0.5, 0, 0);
            me.Facing = Math.Atan2(-me.X, -me.Z);
        }
    }

    private void GoOn(List<Event> events)
    {
        switch (Phase)
        {
            case Phase.Entrance or Phase.Corner:
                if (Phase == Phase.Corner)
                {
                    Round++;
                    Place();
                }

                foreach (var fighter in Fighters)
                {
                    fighter.Do(Move.Stand, Time);
                }

                (Phase, PhaseEnds, Winner) = (Phase.Fight, Time + RoundSeconds, -1);
                _minds[0].Begin(Time);
                _minds[1].Begin(Time);
                events.Add(new Event(Happened.Bell, Time, -1, Power: Round));
                break;

            case Phase.Fight:
                // Out of time: who stands better has won the round
                EndRound(Fighters[0].Balance >= Fighters[1].Balance ? 0 : 1, events);
                break;

            case Phase.RoundOver:
                if (Rounds.Max() >= RoundsToWin)
                {
                    Winner = Rounds[0] > Rounds[1] ? 0 : 1;
                    (Phase, PhaseEnds) = (Phase.Over, double.MaxValue);
                    events.Add(new Event(Happened.BoutEnd, Time, Winner));
                    break;
                }

                foreach (var fighter in Fighters)
                {
                    // A rest gives most back, but a hard round is still felt
                    fighter.Ceiling = 82 + 0.18 * fighter.Ceiling;
                    fighter.Balance = Math.Max(fighter.Balance, 0.6 * fighter.Ceiling + 0.4 * fighter.Balance + 25);
                    fighter.Balance = Math.Min(fighter.Ceiling, fighter.Balance);
                    fighter.Breath = 100;
                    fighter.Nerve = Math.Min(100, fighter.Nerve + 15);
                    fighter.BlindUntil = 0;
                    fighter.Do(Move.Stand, Time);
                }

                (Phase, PhaseEnds, _cornerSince) = (Phase.Corner, Time + CornerSeconds, Time);
                break;
        }
    }

    private void EndRound(int winner, List<Event> events)
    {
        Winner = winner;
        Rounds[winner]++;
        (Phase, PhaseEnds) = (Phase.RoundOver, Time + RoundOverSeconds);
        Fighters[winner].Suffer(Move.Cheer, Time, RoundOverSeconds);

        if (Fighters[1 - winner].Move != Move.Sit)
        {
            Fighters[1 - winner].Do(Move.Stand, Time);
        }

        events.Add(new Event(Happened.RoundEnd, Time, winner, Power: Round));
    }

    private void Fight(double dt, List<Event> events)
    {
        for (var who = 0; who < 2; who++)
        {
            Rest(who, dt, events);
            _minds[who].Think(this, who, events);
        }

        for (var who = 0; who < 2; who++)
        {
            Walk(who, dt, events);
        }

        for (var who = 0; who < 2 && Phase == Phase.Fight; who++)
        {
            Land(who, events);
        }

        KeepApart();

        for (var who = 0; who < 2 && Phase == Phase.Fight; who++)
        {
            Finish(who, events);
        }
    }

    private void Rest(int who, double dt, List<Event> events)
    {
        var me = Fighters[who];
        var wasTired = me.IsTired;
        var perSecond = me.Move == Move.Away ? 13 : me.Move is Move.Stand or Move.Coil ? 5 : 2;
        me.Breath = Math.Min(100, me.Breath + perSecond * me.Creature.Lungs * dt);

        if (Time - _lastTrouble > 2.5)
        {
            me.Balance = Math.Min(me.Ceiling, me.Balance + 1.2 * dt);
        }

        var calm = _minds[who].Plan(Time).Contains(Tactic.BelieveInYourself) ? 92 : 70;
        me.Nerve += Math.Clamp(calm - me.Nerve, -1, 1) * dt * 1.4;

        if (!wasTired && me.IsTired)
        {
            events.Add(new Event(Happened.Tired, Time, who));
        }
    }

    private void Walk(int who, double dt, List<Event> events)
    {
        var (me, you) = (Fighters[who], Fighters[1 - who]);
        var (dx, dz) = (you.X - me.X, you.Z - me.Z);
        var distance = Math.Max(0.01, Math.Sqrt(dx * dx + dz * dz));
        var (fx, fz) = (dx / distance, dz / distance);
        var speed = me.Creature.Speed * (me.IsTired ? 0.7 : 1) * (0.85 + 0.15 * me.Nerve / 100);
        double wantX = 0, wantZ = 0, grip = 7;
        var active = me.IsActive(Time);

        switch (me.Move)
        {
            case Move.Stand:
                // A slow dance at a little more than arm's length
                var gap = distance - 2.7;
                var sway = Math.Sin(Time * 0.7 + who * 2.1) * 0.55;
                (wantX, wantZ) = (fx * gap * 1.6 - fz * sway, fz * gap * 1.6 + fx * sway);
                break;

            case Move.Coil:
                (wantX, wantZ) = (fx * (distance - 2.6), fz * (distance - 2.6));
                break;

            case Move.Away:
                // Backwards, and along the ropes when there is no more room
                var edge = Math.Max(Math.Abs(me.X), Math.Abs(me.Z)) > Half - 0.5;
                (wantX, wantZ) = edge ? (-fz * 2.2 - me.X * 0.5, fx * 2.2 - me.Z * 0.5) : (-fx * 2.3, -fz * 2.3);
                break;

            case Move.Circle when active:
                var round = distance > 2.2 ? 0.9 : 0.1;
                (wantX, wantZ, grip) = ((-fz * me.Aim.X * 4.6 + fx * round) * speed, (fx * me.Aim.X * 4.6 + fz * round) * speed, 12);
                break;

            case Move.Dodge when active:
                // Once at the word, and again when the rush comes
                var early = Time - me.Since < 0.42 || (Moves.IsAttack(you.Move) && you.IsActive(Time) && !you.IsSpent) ? 4.4 : 0.6;
                (wantX, wantZ, grip) = (-fz * me.Aim.X * early, fx * me.Aim.X * early, 14);
                break;

            case Move.Belly or Move.Roll when active && !me.IsSpent:
                var (ax, az) = (Math.Sin(me.Facing), Math.Cos(me.Facing));
                var rush = me.Move == Move.Belly ? 8.2 : 6.8;
                (wantX, wantZ, grip) = (ax * rush, az * rush, 16);
                break;

            case Move.Grab or Move.Tickle when active && !me.IsSpent && distance > Touch + 0.1:
                (wantX, wantZ, grip) = (Math.Sin(me.Facing) * 3.4, Math.Cos(me.Facing) * 3.4, 14);
                break;

            case Move.Belly or Move.Roll when me.IsWindingUp(Time):
                // Leans back before the run
                (wantX, wantZ) = distance < 3 ? (-fx * 0.9, -fz * 0.9) : (0, 0);
                break;

            case Move.Grab or Move.Tickle when me.IsWindingUp(Time) && distance > 2.2:
                (wantX, wantZ) = (fx * 1.6, fz * 1.6);
                break;

            case Move.Fly:
                grip = 1.6;
                break;

            case Move.Reel or Move.Giggle:
                grip = 4;
                break;
        }

        var hold = 1 - Math.Exp(-grip * dt);
        me.Vx += (wantX - me.Vx) * hold;
        me.Vz += (wantZ - me.Vz) * hold;
        me.X += me.Vx * dt;
        me.Z += me.Vz * dt;
        TouchRopes(who, events);

        // Somebody who is helpless, or in the middle of a charge, doesn't turn. That is how one can get behind them
        var turn = Moves.IsHelpless(me.Move) ? 0.15 : active && Moves.IsAttack(me.Move) ? 0 : me.IsWindingUp(Time) ? 2.4 : Time < me.BlindUntil ? 1.2 : 5;
        var off = Math.IEEERemainder(Math.Atan2(fx, fz) - me.Facing, 2 * Math.PI);
        me.Facing += Math.Clamp(off, -turn * dt, turn * dt);
    }

    private void TouchRopes(int who, List<Event> events)
    {
        var me = Fighters[who];
        var fast = Math.Sqrt(me.Vx * me.Vx + me.Vz * me.Vz);
        var isOut = Math.Abs(me.X) > Half || Math.Abs(me.Z) > Half;

        if (!isOut)
        {
            return;
        }

        if (Math.Abs(me.X) > Half)
        {
            me.X = Math.Sign(me.X) * Half;
            me.Vx *= fast > 2 ? -0.62 : 0;
        }

        if (Math.Abs(me.Z) > Half)
        {
            me.Z = Math.Sign(me.Z) * Half;
            me.Vz *= fast > 2 ? -0.62 : 0;
        }

        if (fast > 2)
        {
            // Somebody who runs along the ropes touches them in every step
            if (Time - _ropesAt[who] > RopesRest)
            {
                events.Add(new Event(Happened.Ropes, Time, who, me.Move, Math.Min(1, fast / 8)));
            }

            _ropesAt[who] = Time;

            if (me.Move is Move.Belly or Move.Roll && !me.IsSpent)
            {
                Miss(who, events);
            }
        }
    }

    private void KeepApart()
    {
        var (a, b) = (Fighters[0], Fighters[1]);
        var distance = Math.Max(0.01, Distance);
        var gap = Touch - distance;

        if (gap <= 0 || a.Move == Move.Fly || b.Move == Move.Fly)
        {
            return;
        }

        var (fx, fz) = ((b.X - a.X) / distance, (b.Z - a.Z) / distance);
        var share = b.Creature.Weight / (a.Creature.Weight + b.Creature.Weight);
        a.X -= fx * gap * share;
        a.Z -= fz * gap * share;
        b.X += fx * gap * (1 - share);
        b.Z += fz * gap * (1 - share);

        foreach (var fighter in Fighters)
        {
            fighter.X = Math.Clamp(fighter.X, -Half, Half);
            fighter.Z = Math.Clamp(fighter.Z, -Half, Half);
        }
    }

    /// <summary>Lets an attack hit or miss.</summary>
    private void Land(int who, List<Event> events)
    {
        var (me, you) = (Fighters[who], Fighters[1 - who]);

        if (!Moves.IsAttack(me.Move) || me.IsSpent || !me.IsActive(Time))
        {
            return;
        }

        var late = Time - me.Since - me.Windup;
        var isPie = me.Move == Move.Pie;

        // A pie arrives at the end of its flight. The others hit as soon as they touch
        if (isPie ? late < me.Strike - 0.06 : Distance > Touch + 0.22)
        {
            // A defence that is running when the rush passes has worked, whether they touched or not
            if (!isPie && late > me.Strike - 0.06)
            {
                if (you.IsActive(Time) && Moves.Beats(you.Move, me.Move))
                {
                    Evade(who, events);
                }
                else
                {
                    Miss(who, events);
                }
            }

            return;
        }

        if (you.Move is Move.Fly or Move.Sit)
        {
            Miss(who, events);
            return;
        }

        if (Moves.IsDefence(you.Move) && Time - you.Since < you.Windup + you.Strike + 0.1 && Moves.Beats(you.Move, me.Move))
        {
            Evade(who, events);
            return;
        }

        if (you.Move == Move.Brace && you.IsActive(Time) && me.Move is Move.Belly or Move.Roll)
        {
            me.IsSpent = true;
            Hurt(1 - who, me.Move, Moves.Of(me.Move).Power * 0.25, events, isQuiet: true);
            Hurt(who, me.Move, 5, events, isQuiet: true);
            Push(who, 1 - who, 4.5);
            me.Suffer(Move.Reel, Time, 1.2);
            events.Add(new Event(Happened.Blocked, Time, 1 - who, me.Move, 0.5, you.ByCommand != null));
            Credit(1 - who, me.Move, Move.Brace, isAnswer: true);
            return;
        }

        if (me.Move == you.Move && me.Move is Move.Belly or Move.Roll && you.IsActive(Time) && !you.IsSpent)
        {
            Clash(who, events);
            return;
        }

        Hit(who, events);
    }

    private void Clash(int who, List<Event> events)
    {
        var (me, you) = (Fighters[who], Fighters[1 - who]);
        me.IsSpent = you.IsSpent = true;
        var mine = me.Creature.Weight * me.Force;
        var yours = you.Creature.Weight * you.Force;
        Hurt(1 - who, me.Move, 11 * mine / yours, events, isQuiet: true);
        Hurt(who, you.Move, 11 * yours / mine, events, isQuiet: true);
        Push(who, 1 - who, 6);
        Push(1 - who, who, 6);

        foreach (var fighter in Fighters.Where(f => f.Move != Move.Sit))
        {
            fighter.Suffer(Move.Reel, Time, 0.8);
        }

        events.Add(new Event(Happened.Clash, Time, who, Move.Belly, 1));
    }

    private void Hit(int who, List<Event> events)
    {
        var (me, you) = (Fighters[who], Fighters[1 - who]);
        var move = me.Move;
        var by = me.ByCommand != null;
        me.IsSpent = true;
        Blame(1 - who);
        var isBehind = IsBehind(who) && move != Move.Pie;
        var power = Moves.Of(move).Power * me.Force * (isBehind ? 1.45 : 1) * (you.IsOpen(Time) ? 1.35 : 1) * (me.IsTired ? 0.7 : 1);

        // A pie weighs the same whoever throws it
        power *= move is Move.Pie or Move.Tickle ? 1 : Math.Pow(me.Creature.Weight / you.Creature.Weight, 0.5);
        power *= 0.9 + 0.2 * _random.NextDouble();
        Credit(who, null, isBehind ? Move.Circle : move, isAnswer: false);

        if (isBehind)
        {
            events.Add(new Event(Happened.Behind, Time, who, move, 1, by));
        }

        events.Add(new Event(move == Move.Pie ? Happened.Splat : Happened.Hit, Time, who, move, power / 20, by));
        you.Nerve -= 4;

        switch (move)
        {
            case Move.Belly or Move.Roll:
                Push(1 - who, who, 5.5 + power * 0.16);
                you.Suffer(power > 21 ? Move.Fly : Move.Reel, Time, power > 21 ? 1.0 : 0.75);
                break;

            case Move.Grab:
                Push(1 - who, who, 7);
                you.Suffer(Move.Fly, Time, 1.1);
                break;

            case Move.Tickle:
                you.Suffer(Move.Giggle, Time, 1.25);
                you.Breath = Math.Max(0, you.Breath - 14);
                break;

            case Move.Pie:
                you.BlindUntil = Time + 3.4;
                you.Suffer(Move.Reel, Time, 0.5);
                break;
        }

        Hurt(1 - who, move, power, events);
    }

    private void Evade(int who, List<Event> events)
    {
        var (me, you) = (Fighters[who], Fighters[1 - who]);
        me.IsSpent = true;
        events.Add(new Event(Happened.Evaded, Time, 1 - who, me.Move, 1, you.ByCommand != null));
        Credit(1 - who, me.Move, you.Move, isAnswer: true);
        me.Suffer(Move.Reel, Time, Moves.Of(me.Move).Open);
        _minds[1 - who].SeesOpening(Time);
    }

    private void Miss(int who, List<Event> events)
    {
        var me = Fighters[who];
        me.IsSpent = true;
        events.Add(new Event(Happened.Missed, Time, who, me.Move, 0.5, me.ByCommand != null));
        me.Suffer(Move.Reel, Time, Moves.Of(me.Move).Open * 0.6);
    }

    private void Hurt(int who, Move by, double power, List<Event> events, bool isQuiet = false)
    {
        var me = Fighters[who];
        me.Balance = Math.Max(0, me.Balance - power);
        me.Ceiling = Math.Max(20, me.Ceiling - power * 0.55);
        _lastTrouble = Time;

        if (me.Balance > 0 || Phase != Phase.Fight)
        {
            return;
        }

        me.Suffer(Move.Sit, Time, 99);
        Tallies[who].Falls++;
        events.Add(new Event(Happened.Dizzy, Time, who, by, isQuiet ? 0.5 : 1));
        EndRound(1 - who, events);
    }

    private void Push(int who, int by, double speed)
    {
        var (me, from) = (Fighters[who], Fighters[by]);
        var distance = Math.Max(0.01, Distance);
        me.Vx = (me.X - from.X) / distance * speed;
        me.Vz = (me.Z - from.Z) / distance * speed;
    }

    /// <summary>Whether a fighter stands where the other one can't see them.</summary>
    public bool IsBehind(int who)
    {
        var (me, you) = (Fighters[who], Fighters[1 - who]);
        var toMe = Math.Atan2(me.X - you.X, me.Z - you.Z);
        return Math.Abs(Math.IEEERemainder(toMe - you.Facing, 2 * Math.PI)) > 1.75;
    }

    private void Credit(int who, Move? threat, Move move, bool isAnswer)
    {
        var tally = Tallies[who];
        var isCommanded = Fighters[who].ByCommand != null;

        if (isAnswer && threat is { } answered)
        {
            if (isCommanded)
            {
                tally.Answers[answered] = tally.Answers.GetValueOrDefault(answered) + 1;
            }
        }
        else
        {
            tally.Habits[move] = tally.Habits.GetValueOrDefault(move) + 1;
        }

        if (isCommanded)
        {
            tally.GoodAdvice++;
            Fighters[who].Trust = Math.Min(0.98, Fighters[who].Trust + 0.02);
        }
    }

    /// <summary>A fighter who is hit while doing what the coach said believes the coach a little less.</summary>
    private void Blame(int who)
    {
        if (Fighters[who].ByCommand != null && Fighters[who].Move is not Move.Coil)
        {
            Tallies[who].BadAdvice++;
            Fighters[who].Trust = Math.Max(0.15, Fighters[who].Trust - 0.025);
        }
    }

    private void Finish(int who, List<Event> events)
    {
        var me = Fighters[who];

        if (me.Move == Move.Stand || !me.IsDone(Time))
        {
            return;
        }

        if (me.Move == Move.Coil)
        {
            events.Add(new Event(Happened.Waited, Time, who));
        }

        me.Do(Move.Stand, Time);
        _minds[who].IsFree(Time);
    }
}

/// <summary>What a fighter learnt and suffered in one bout.</summary>
public sealed class Tally
{
    public Dictionary<Move, int> Habits { get; } = [];

    public Dictionary<Move, int> Answers { get; } = [];

    public int Falls { get; set; }

    public int GoodAdvice { get; set; }

    public int BadAdvice { get; set; }
}
