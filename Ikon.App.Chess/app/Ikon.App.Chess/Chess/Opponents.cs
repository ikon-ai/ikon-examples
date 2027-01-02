namespace Chess;

public sealed record Opponent(
    string Id,
    string Name,
    string Style,
    string Lesson,
    string Key,
    EvalStyle Eval,
    double CaptureBias,
    double CheckBias,
    double TrickBias,
    int PaceMs);

// How the player tends to go wrong, which the Mirror copies.
public sealed record MistakeProfile(int Moves = 0, int Blunders = 0, int Risky = 0, int MissedThreats = 0, int Hung = 0)
{
    public double BlunderRate => Moves < 10 ? 0.12 : Math.Clamp((double)Blunders / Moves, 0.02, 0.4);

    public double RiskyRate => Moves < 10 ? 0.2 : Math.Clamp((double)Risky / Moves, 0.02, 0.5);
}

public static class Opponents
{
    public static readonly IReadOnlyList<Opponent> All =
    [
        new("attacker", "The Attacker", "Builds pressure against your king.", "Spot threats and defend.", "rose",
            new EvalStyle(KingPressure: 1.6, Safety: 0.6), CaptureBias: 0.1, CheckBias: 45, TrickBias: 10, PaceMs: 500),
        new("collector", "The Collector", "Takes whatever is on offer.", "Notice poisoned captures.", "amber",
            new EvalStyle(Material: 1.15), CaptureBias: 0.9, CheckBias: 0, TrickBias: 0, PaceMs: 700),
        new("architect", "The Architect", "Develops and improves, quietly.", "Form plans without tactics.", "sky",
            new EvalStyle(Development: 1.4, Mobility: 1.2), CaptureBias: -0.1, CheckBias: -10, TrickBias: 0, PaceMs: 1100),
        new("trickster", "The Trickster", "Sets traps and complications.", "Check every forcing move.", "violet",
            new EvalStyle(KingPressure: 0.6, Mobility: 0.6), CaptureBias: 0.1, CheckBias: 25, TrickBias: 70, PaceMs: 800),
        new("mirror", "The Mirror", "Makes the mistakes you make.", "Recognise your own habits.", "emerald",
            EvalStyle.Neutral, CaptureBias: 0, CheckBias: 0, TrickBias: 0, PaceMs: 800),
    ];

    public static Opponent Get(string id) => All.FirstOrDefault(o => o.Id == id) ?? All[0];

    // Chooses a move as this opponent at a level from 1 (gentle) to 5 (sharp).
    public static Move Choose(Opponent opponent, int level, Position p, Random random, MistakeProfile? mirror = null)
    {
        level = Math.Clamp(level, 1, 5);
        var depth = level >= 4 ? 3 : 2;
        var search = new Search(opponent.Eval, nodeLimit: 120_000);
        var scored = search.ScoreAll(p, depth);
        if (scored.Count == 1)
        {
            return scored[0].Move;
        }

        var best = scored[0].Score;
        // Weakness comes mostly from slips; the noise is kept below the style biases so each opponent still plays like itself.
        var noise = level switch { 1 => 70.0, 2 => 45.0, 3 => 28.0, 4 => 14.0, _ => 5.0 };
        var slip = level switch { 1 => 0.22, 2 => 0.14, 3 => 0.08, 4 => 0.04, _ => 0.015 };
        if (opponent.Id == "mirror" && mirror != null)
        {
            slip = mirror.BlunderRate;
            noise = 40 + 300 * mirror.RiskyRate;
        }

        // A forced mate is never thrown away, whatever the level.
        if (best >= Search.Mate - 100)
        {
            return scored[0].Move;
        }

        if (random.NextDouble() < slip)
        {
            // A natural slip: a plausible move that is worse, never one that walks into mate.
            var plausible = scored
                .Where(s => best - s.Score is >= 100 and <= 450 && s.Score > -Search.Mate + 100)
                .Where(s => p.IsCapture(s.Move) || GivesCheck(p, s.Move) || Piece.Kind(p.Board[s.Move.From]) is Piece.Knight or Piece.Bishop or Piece.Queen)
                .ToList();
            if (plausible.Count > 0)
            {
                return plausible[random.Next(plausible.Count)].Move;
            }
        }

        Move choice = scored[0].Move;
        var top = double.MinValue;
        foreach (var s in scored)
        {
            if (s.Score <= -Search.Mate + 100 && best > -Search.Mate + 100)
            {
                continue;
            }

            var utility = s.Score + Gaussian(random) * noise;
            var captured = p.CapturedKind(s.Move);
            if (captured != 0)
            {
                utility += opponent.CaptureBias * Piece.Value(captured) * 0.5;
            }

            if (opponent.CheckBias != 0 && GivesCheck(p, s.Move))
            {
                utility += opponent.CheckBias;
            }

            if (opponent.TrickBias != 0 && SetsQuestion(p, s.Move))
            {
                utility += opponent.TrickBias;
            }

            if (opponent.Eval.Development > 0)
            {
                utility += DevelopmentBonus(p, s.Move) * opponent.Eval.Development;
            }

            if (utility > top)
            {
                top = utility;
                choice = s.Move;
            }
        }

        return choice;
    }

    // A knight or bishop leaving its home rank, or castling, early in the game.
    private static double DevelopmentBonus(Position p, Move m)
    {
        if (p.FullMove > 12)
        {
            return 0;
        }

        var piece = p.Board[m.From];
        var kind = Piece.Kind(piece);
        var home = Piece.IsWhite(piece) ? 0 : 7;
        if (kind == Piece.King && Math.Abs(m.To - m.From) == 2)
        {
            return 45;
        }

        if (kind is Piece.Knight or Piece.Bishop && Sq.Rank(m.From) == home)
        {
            return 30;
        }

        // Central pawns open the way for the pieces; edge pawns and the f-pawn do not.
        if (kind == Piece.Pawn && Sq.File(m.From) is 3 or 4)
        {
            return 20;
        }

        return kind is Piece.Pawn && Sq.File(m.From) is 0 or 5 or 7 ? -25 : 0;
    }

    public static bool GivesCheck(Position p, Move m)
    {
        p.Make(m);
        var check = p.InCheck();
        p.Unmake();
        return check;
    }

    // The move forces the opponent to respond: it attacks something worth more than itself or unguarded.
    private static bool SetsQuestion(Position p, Move m)
    {
        var them = p.SideToMove ^ Piece.Black;
        p.Make(m);
        try
        {
            var value = Piece.Value(Piece.Kind(p.Board[m.To]));
            return p.AttacksFrom(m.To).Any(t =>
                p.Board[t] != Piece.None && Piece.Color(p.Board[t]) == them && Piece.Kind(p.Board[t]) != Piece.King
                && (Piece.Value(Piece.Kind(p.Board[t])) > value || p.AttackersOf(t, them).Count == 0));
        }
        finally
        {
            p.Unmake();
        }
    }

    private static double Gaussian(Random random)
    {
        var u1 = 1.0 - random.NextDouble();
        var u2 = random.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }
}
