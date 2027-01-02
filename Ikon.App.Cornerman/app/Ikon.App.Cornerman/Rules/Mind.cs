public enum Heard
{
    Obeyed,
    /// <summary>The fighter does it as soon as they can.</summary>
    Soon,
    /// <summary>The fighter knows better.</summary>
    Refused,
    /// <summary>Too many words at once.</summary>
    Muddled,
    Sulking,
    /// <summary>A word for the heart and not for the feet.</summary>
    Felt,
}

/// <summary>What a fighter does on their own, and how they take what the coach shouts.</summary>
public sealed class Mind(Random random)
{
    // A command that comes in the middle of something else is still good for this long
    private const double Patience = 0.75;

    // Seconds in which more than a few commands are only noise
    private const double Breather = 5;
    private const int EasyToFollow = 3;

    private readonly List<double> _heard = [];
    private readonly List<(Tactic Tactic, double Until)> _plan = [];
    private (Command Command, double Until, double Hurry)? _waiting;
    private (Move Move, double At)? _answer;
    private double _nextIdea;
    private double _seen = -1;
    private double _lastPraise = -99;
    private double _opening = -99;

    /// <summary>The attack that the coach named last. "Now!" means this one.</summary>
    private Move? _named;

    /// <summary>What the fighter tries to do at the moment.</summary>
    public IReadOnlyList<Tactic> Plan(double now) => [.. _plan.Where(p => p.Until > now).Select(p => p.Tactic)];

    /// <summary>Takes on a tactic for a while. The oldest one is forgotten when there are too many.</summary>
    public void Adopt(Tactic tactic, double until)
    {
        _plan.RemoveAll(p => p.Tactic == tactic);
        _plan.Add((tactic, until));

        if (_plan.Count > Tactics.Most)
        {
            _plan.RemoveAt(0);
        }
    }

    public void Forget() => _plan.Clear();

    public void Begin(double now)
    {
        (_waiting, _answer, _seen, _named) = (null, null, -1, null);
        _nextIdea = now + 1.2 + random.NextDouble() * 0.8;
        _heard.Clear();
    }

    public void IsFree(double now) => _nextIdea = Math.Max(_nextIdea, now + 0.25 + random.NextDouble() * 0.5);

    /// <summary>The other one has just missed and stands there.</summary>
    public void SeesOpening(double now) => _opening = now;

    /// <summary>What a talk in the corner does to the heart.</summary>
    /// <param name="kindness">1 for kind words, -1 for mean ones and 0 for others.</param>
    public void Feel(Wrestler me, int kindness)
    {
        me.Trust = Math.Clamp(me.Trust + (kindness > 0 ? 0.03 : kindness < 0 ? -0.08 : 0.005), 0.15, 0.98);
        me.Nerve = Math.Clamp(me.Nerve + kindness * 12, 0, 100);
    }

    /// <param name="loud">-1 for a whisper, 0 for a normal voice and 1 for a real shout.</param>
    public Heard Hear(Bout bout, int who, Command command, double loud, List<Event> events)
    {
        var me = bout.Fighters[who];
        var now = bout.Time;

        switch (command)
        {
            case Command.Insult:
                me.SulksUntil = now + 7;
                me.Trust = Math.Max(0.15, me.Trust - 0.07);
                me.Nerve = Math.Max(0, me.Nerve - 20);
                events.Add(new Event(Happened.Sulked, now, who));
                return Heard.Sulking;

            case Command.Praise:
                var isFresh = now - _lastPraise > 5;
                me.Nerve = Math.Min(100, me.Nerve + (isFresh ? 18 : 4));
                me.SulksUntil = Math.Min(me.SulksUntil, now + (isFresh ? 1 : 3));

                if (isFresh)
                {
                    me.Trust = Math.Min(0.98, me.Trust + 0.01);
                    me.Balance = Math.Min(me.Ceiling, me.Balance + 4);
                    _lastPraise = now;
                }

                return Heard.Felt;

            case Command.Calm:
                // Nobody has ever calmed down because somebody screamed it
                me.Nerve = Math.Clamp(me.Nerve + (loud > 0.4 ? -6 : 20), 0, 100);
                return Heard.Felt;
        }

        if (now < me.SulksUntil)
        {
            return Heard.Sulking;
        }

        _heard.RemoveAll(t => t < now - Breather);
        _heard.Add(now);
        me.Nerve = Math.Max(0, me.Nerve - Math.Max(0, loud) * 4);
        var tooMany = Math.Max(0, _heard.Count - EasyToFollow);

        if (random.NextDouble() < tooMany * 0.24)
        {
            me.Nerve = Math.Max(0, me.Nerve - 6);
            return Heard.Muddled;
        }

        var doubt = me.Creature.Stubborn * (1 - me.Trust) * (loud > 0.4 ? 0.6 : loud < -0.4 ? 1.7 : 1);

        if (random.NextDouble() < doubt)
        {
            events.Add(new Event(Happened.Refused, now, who, Moves.Asked(command) ?? Move.Stand));
            _nextIdea = Math.Min(_nextIdea, now + 0.2);
            return Heard.Refused;
        }

        if (Moves.Asked(command) is { } named && Moves.IsAttack(named))
        {
            _named = named;
        }

        _answer = null;
        var hurry = 1 - 0.14 * Math.Clamp(loud, 0, 1);

        if (Obey(bout, who, command, hurry, events))
        {
            return Heard.Obeyed;
        }

        _waiting = (command, now + Patience, hurry);
        return Heard.Soon;
    }

    public void Think(Bout bout, int who, List<Event> events)
    {
        var now = bout.Time;
        var (me, you) = (bout.Fighters[who], bout.Fighters[1 - who]);

        if (_waiting is { } waiting)
        {
            if (now > waiting.Until || Obey(bout, who, waiting.Command, waiting.Hurry, events))
            {
                _waiting = null;
            }

            return;
        }

        See(bout, who);

        if (_answer is { } answer && now >= answer.At)
        {
            _answer = null;

            if (bout.Start(who, answer.Move, null, events))
            {
                return;
            }
        }

        if (now < _nextIdea || !me.CanAct(now) || me.Move != Move.Stand || now < me.SulksUntil)
        {
            return;
        }

        if (Idea(bout, me, you, now) is { } idea)
        {
            bout.Start(who, idea, null, events, you.IsOpen(now) ? 0.72 : 1);
        }

        _nextIdea = now + Pause(now);
    }

    private double Pause(double now)
    {
        var plan = Plan(now);
        var eager = plan.Contains(Tactic.PressHard) ? 0.55 : plan.Contains(Tactic.KeepAway) || plan.Contains(Tactic.WaitAndCounter) || plan.Contains(Tactic.SaveBreath) ? 1.5 : 1;
        return (0.7 + random.NextDouble() * 1.5) * eager;
    }

    private bool Obey(Bout bout, int who, Command command, double hurry, List<Event> events)
    {
        var (me, you) = (bout.Fighters[who], bout.Fighters[1 - who]);
        var now = bout.Time;
        var isOpen = you.IsOpen(now) || bout.IsBehind(who);
        Move move;

        if (command == Command.Now)
        {
            move = _named ?? (bout.Distance > 2.6 || isOpen ? Move.Belly : Move.Grab);
        }
        else
        {
            move = Moves.Asked(command) ?? Move.Stand;
        }

        // Nobody has to wind up slowly in front of somebody who can't see it
        if (!bout.Start(who, move, command, events, Moves.IsAttack(move) && isOpen ? hurry * 0.55 : hurry))
        {
            return false;
        }

        // Told early enough, a fighter keeps the defence up until the blow is over
        if (Moves.IsDefence(move) && Moves.IsAttack(you.Move) && !you.IsSpent)
        {
            me.Hold(you.Since + you.Windup + you.Strike + 0.12 - now);
        }

        if (command == Command.Now)
        {
            _named = null;
        }

        events.Add(new Event(Happened.Obeyed, now, who, move, 0, true));
        _nextIdea = now + 1.1;
        return true;
    }

    /// <summary>Notices, or fails to notice, that the other one is up to something.</summary>
    private void See(Bout bout, int who)
    {
        var now = bout.Time;
        var (me, you) = (bout.Fighters[who], bout.Fighters[1 - who]);

        if (!Moves.IsAttack(you.Move) || you.Since <= _seen)
        {
            return;
        }

        _seen = you.Since;

        // An order from the coach is not dropped for an idea of one's own
        if (me.ByCommand != null && Moves.IsDefence(me.Move))
        {
            return;
        }

        var isWarned = Plan(now).Any(t => Tactics.Watches(t) == you.Move);
        var lesson = me.Career.Lessons.GetValueOrDefault(you.Move);
        var clear = 0.55 + 0.45 * me.Nerve / 80;
        var notices = (me.Creature.Wits + lesson * 0.4 + (Plan(now).Contains(Tactic.WaitAndCounter) ? 0.14 : 0)) * clear + (isWarned ? Tactics.Watchful : 0);

        if (now < me.BlindUntil)
        {
            notices *= 0.2;
        }

        if (now < me.SulksUntil)
        {
            notices *= 0.5;
        }

        if (random.NextDouble() > notices)
        {
            return;
        }

        var right = Moves.Asked(Moves.Answer(you.Move))!.Value;
        var knows = 0.55 + lesson * 0.4 + (isWarned ? 0.3 : 0);
        var move = random.NextDouble() < knows ? right : Moves.Defences[random.Next(Moves.Defences.Length)];
        _answer = (move, Math.Max(now + 0.25, you.Since + you.Windup + (you.Move == Move.Pie ? 0.1 : -0.2) + (random.NextDouble() - 0.5) * 0.3));
    }

    private Move? Idea(Bout bout, Wrestler me, Wrestler you, double now)
    {
        var plan = Plan(now);

        if (Moves.IsAttack(you.Move) && !you.IsSpent)
        {
            return null;
        }

        if (now - _opening < 0.6 || you.IsOpen(now))
        {
            _opening = -99;

            if (random.NextDouble() < 0.3 + me.Creature.Wits)
            {
                return Choose(bout, me, plan);
            }
        }

        if (me.Breath < (plan.Contains(Tactic.SaveBreath) ? 55 : 26) && random.NextDouble() < 0.7)
        {
            return Move.Away;
        }

        var chance = random.NextDouble();
        var sneaks = plan.Contains(Tactic.GetBehind) ? 0.45 : 0.06;
        var retreats = plan.Contains(Tactic.KeepAway) || plan.Contains(Tactic.TireThemOut) ? 0.4 : 0.05;

        if (bout.IsBehind(me == bout.Fighters[0] ? 0 : 1))
        {
            return Choose(bout, me, plan);
        }

        if (chance < sneaks)
        {
            return Move.Circle;
        }

        if (chance < sneaks + retreats)
        {
            return Move.Away;
        }

        if (plan.Contains(Tactic.WaitAndCounter) && chance < 0.75)
        {
            return null;
        }

        return Choose(bout, me, plan);
    }

    /// <summary>An attack of the fighter's own choice: what they like, what has worked, and what was agreed.</summary>
    private Move Choose(Bout bout, Wrestler me, IReadOnlyList<Tactic> plan)
    {
        var weights = Moves.Attacks.Select(m => (Move: m, Weight: me.Creature.Likes.GetValueOrDefault(m)
            * (1 + Math.Min(1.2, me.Career.Habits.GetValueOrDefault(m) * 0.06))
            * (plan.Any(t => Tactics.Uses(t) == m) ? 6 : 1)
            * (bout.Distance > 3.4 && m is Move.Grab or Move.Tickle ? 0.4 : 1))).ToList();
        var pick = random.NextDouble() * weights.Sum(w => w.Weight);

        foreach (var (move, weight) in weights)
        {
            pick -= weight;

            if (pick <= 0)
            {
                return move;
            }
        }

        return Move.Belly;
    }
}
