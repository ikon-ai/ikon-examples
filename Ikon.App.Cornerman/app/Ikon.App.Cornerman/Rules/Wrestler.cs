/// <summary>One of the two in the ring, as they are at this moment.</summary>
public sealed class Wrestler(Creature creature, Career career)
{
    public Creature Creature { get; } = creature;

    public Career Career { get; } = career;

    // Place in the ring in metres, and the direction the fighter looks in
    public double X { get; set; }
    public double Z { get; set; }
    public double Vx { get; set; }
    public double Vz { get; set; }
    public double Facing { get; set; }

    /// <summary>At 0 the fighter sits down dizzy, and the round is over.</summary>
    public double Balance { get; set; } = 100;

    /// <summary>What the fighter can still recover to in this round.</summary>
    public double Ceiling { get; set; } = 100;

    public double Breath { get; set; } = 100;

    /// <summary>Calm 100 to flustered 0. Shouting wears it down, and kind words bring it back.</summary>
    public double Nerve { get; set; } = 80;

    public double Trust { get; set; } = career.Trust;

    /// <summary>Until when a pie covers the eyes. Until then the fighter seldom notices an attack without the coach.</summary>
    public double BlindUntil { get; set; }

    /// <summary>Until when the fighter doesn't listen, because somebody was rude.</summary>
    public double SulksUntil { get; set; }

    public Move Move { get; private set; } = Move.Stand;

    public double Since { get; private set; }

    /// <summary>The coach asked for this move, so it says something about the coach.</summary>
    public Command? ByCommand { get; private set; }

    public double Windup { get; private set; }

    public double Strike { get; private set; }

    public double Recover { get; private set; }

    /// <summary>An attack has hit or missed, so it can't hit again.</summary>
    public bool IsSpent { get; set; }

    /// <summary>How well an attack is wound up: 1 is normal, and waiting for the moment makes it more.</summary>
    public double Force { get; set; } = 1;

    /// <summary>For a dodge or a run around the other one: X is the side it goes to, -1 or 1. Z is not used.</summary>
    public (double X, double Z) Aim { get; set; }

    /// <summary>How long the fighter has been waiting for the coach's word, in seconds.</summary>
    public double Coiled(double now) => Move == Move.Coil ? Math.Min(Moves.Of(Move.Coil).Strike, now - Since) : 0;

    public bool IsTired => Breath < 22;

    public bool IsWindingUp(double now) => Moves.IsAttack(Move) && now - Since < Windup;

    /// <summary>A defence works now, or an attack can hit now.</summary>
    public bool IsActive(double now) => now - Since >= Windup && now - Since < Windup + Strike;

    public bool IsDone(double now) => now - Since >= Windup + Strike + Recover;

    /// <summary>The fighter can start something else: nothing happens to them, and they are not in the middle of a strike.</summary>
    public bool CanAct(double now) => !Moves.IsHelpless(Move) && (IsDone(now) || Move is Move.Stand or Move.Circle or Move.Away or Move.Coil or Move.Brace || IsWindingUp(now));

    /// <summary>Somebody who can't defend themselves is hit harder.</summary>
    public bool IsOpen(double now) => Move is Move.Reel or Move.Giggle || IsTired || now < BlindUntil;

    public void Do(Move move, double now, Command? by = null, double hurry = 1)
    {
        var spec = Moves.Of(move);
        var slow = Moves.IsAttack(move) ? (IsTired ? 1.25 : 1) / Math.Sqrt(Creature.Speed) * hurry : 1;
        (Move, Since, ByCommand, IsSpent, Force) = (move, now, by, false, 1);
        (Windup, Strike, Recover) = (spec.Windup * slow, spec.Strike, spec.Recover);
        Breath = Math.Max(0, Breath - spec.Breath);
    }

    /// <summary>Keeps a defence up for at least this long from now.</summary>
    public void Hold(double seconds) => Strike = Math.Max(Strike, seconds);

    /// <summary>Something happens to the fighter for a while.</summary>
    public void Suffer(Move move, double now, double seconds)
    {
        (Move, Since, ByCommand, IsSpent, Force) = (move, now, null, false, 1);
        (Windup, Strike, Recover) = (0, seconds, 0);
    }
}
