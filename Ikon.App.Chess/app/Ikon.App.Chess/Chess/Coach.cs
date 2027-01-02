namespace Chess;

public sealed record Arrow(
    [property: JsonPropertyName("from")] string From,
    [property: JsonPropertyName("to")] string To,
    [property: JsonPropertyName("kind")] string Kind);

// One move of a line and the position after it. Loose lists the pieces, of either side, that can be taken for free there.
public sealed record LineStep(
    [property: JsonPropertyName("uci")] string Uci,
    [property: JsonPropertyName("san")] string San,
    [property: JsonPropertyName("fen")] string Fen,
    [property: JsonPropertyName("loose")] List<string> Loose);

public sealed record Insight(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("why")] string Why,
    [property: JsonPropertyName("arrows")] List<Arrow> Arrows,
    [property: JsonPropertyName("revealAt")] int RevealAt);

public sealed record MoveInfo(
    [property: JsonPropertyName("uci")] string Uci,
    [property: JsonPropertyName("san")] string San,
    [property: JsonPropertyName("grade")] string Grade,
    [property: JsonPropertyName("score")] int Score,
    [property: JsonPropertyName("insight")] Insight? Insight,
    [property: JsonPropertyName("line")] List<LineStep> Line);

public sealed record Threat(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("why")] string Why,
    [property: JsonPropertyName("arrows")] List<Arrow> Arrows,
    [property: JsonPropertyName("line")] List<LineStep> Line);

public sealed record Relation(
    [property: JsonPropertyName("attacks")] List<string> Attacks,
    [property: JsonPropertyName("defends")] List<string> Defends,
    [property: JsonPropertyName("attackedBy")] List<string> AttackedBy,
    [property: JsonPropertyName("defendedBy")] List<string> DefendedBy);

public sealed record PositionPack(
    [property: JsonPropertyName("fen")] string Fen,
    [property: JsonPropertyName("moves")] List<MoveInfo> Moves,
    [property: JsonPropertyName("best")] string? Best,
    [property: JsonPropertyName("threats")] List<Threat> Threats,
    [property: JsonPropertyName("relations")] Dictionary<string, Relation> Relations,
    [property: JsonPropertyName("loose")] List<string> Loose);

// Everything the coach says comes from the search: a label is given only when the line proves it.
public static class Coach
{
    public const int AnalysisDepth = 3;

    public static PositionPack Analyse(string fen, int depth = AnalysisDepth)
    {
        var p = Position.FromFen(fen);
        var search = new Search();
        var scored = search.ScoreAll(p, depth);
        var best = scored.Count > 0 ? scored[0].Score : 0;
        var baseline = search.Evaluate(p);
        var moves = new List<MoveInfo>(scored.Count);
        foreach (var s in scored)
        {
            var insight = Describe(p, s, best, baseline);
            moves.Add(new MoveInfo(s.Move.Uci, p.San(s.Move), Grade(s.Score, best), s.Score, insight, Steps(p, s.Line, 6)));
        }

        return new PositionPack(fen, moves, scored.Count > 0 ? scored[0].Move.Uci : null, Threats(p), Relations(p), LooseSquares(p));
    }

    // Only the legal moves, for a board that gives no advice (a duel between two people).
    public static PositionPack LegalOnly(string fen)
    {
        var p = Position.FromFen(fen);
        var moves = p.LegalMoves().Select(m => new MoveInfo(m.Uci, p.San(m), "ok", 0, null, [])).ToList();
        return new PositionPack(fen, moves, null, [], [], []);
    }

    // What the side not to move could do if it were their turn now.
    public static List<Threat> Threats(Position p)
    {
        var threats = new List<Threat>();
        if (p.InCheck())
        {
            var checker = p.AttackersOf(p.KingSquare(p.SideToMove), p.SideToMove ^ Piece.Black);
            var arrows = checker.Select(c => new Arrow(Sq.Name(c), Sq.Name(p.KingSquare(p.SideToMove)), "danger")).ToList();
            threats.Add(new Threat("Check", "", arrows, []));
            return threats;
        }

        var them = p.Clone();
        them.Make(Move.Null);
        var search = new Search(nodeLimit: 150_000);
        var baseline = search.Evaluate(them);
        var scored = search.ScoreAll(them, 2);
        if (scored.Count == 0)
        {
            return threats;
        }

        foreach (var s in scored.Take(3))
        {
            var gain = s.Score - baseline;
            if (s.Score < Search.Mate - 100 && gain < 150)
            {
                break;
            }

            var insight = Describe(them, s, scored[0].Score, baseline);
            var label = s.Score >= Search.Mate - 100 ? "Mate threat" : insight?.Label ?? "Threat";
            var why = ThreatWhy(them, s);
            var arrows = insight?.Arrows.Count > 0 ? insight.Arrows : [new Arrow(Sq.Name(s.Move.From), Sq.Name(s.Move.To), "danger")];
            threats.Add(new Threat(label, why, arrows.Select(a => a with { Kind = "danger" }).ToList(), Steps(them, s.Line, 4)));
            if (threats.Count >= 2)
            {
                break;
            }
        }

        return threats;
    }

    public static Dictionary<string, Relation> Relations(Position p)
    {
        var result = new Dictionary<string, Relation>();
        for (var s = 0; s < 64; s++)
        {
            var piece = p.Board[s];
            if (piece == Piece.None)
            {
                continue;
            }

            var own = Piece.Color(piece);
            var enemy = own ^ Piece.Black;
            var attacks = new List<string>();
            var defends = new List<string>();
            foreach (var t in p.AttacksFrom(s))
            {
                var target = p.Board[t];
                if (target == Piece.None)
                {
                    continue;
                }

                (Piece.Color(target) == own ? defends : attacks).Add(Sq.Name(t));
            }

            result[Sq.Name(s)] = new Relation(
                attacks,
                defends,
                p.AttackersOf(s, enemy).Select(Sq.Name).ToList(),
                p.AttackersOf(s, own).Select(Sq.Name).ToList());
        }

        return result;
    }

    public static string Grade(int score, int best)
    {
        if (best >= Search.Mate - 100 && score >= Search.Mate - 100)
        {
            return score == best ? "best" : "good";
        }

        var loss = best - score;
        return loss switch
        {
            <= 15 => "best",
            <= 60 => "good",
            <= 150 => "ok",
            <= 300 => "risky",
            _ => "blunder",
        };
    }

    public static List<LineStep> Steps(Position start, List<Move> line, int max)
    {
        var p = start.Clone();
        var steps = new List<LineStep>();
        foreach (var m in line.Take(max))
        {
            if (!p.LegalMoves().Contains(m))
            {
                break;
            }

            var san = p.San(m);
            p.Make(m);
            steps.Add(new LineStep(m.Uci, san, p.ToFen(), LooseSquares(p)));
        }

        return steps;
    }

    // Names the idea behind a move, but only one the search's line bears out.
    public static Insight? Describe(Position p, ScoredMove scored, int best, int baseline)
    {
        var m = scored.Move;
        var line = scored.Line;
        var us = p.SideToMove;
        var them = us ^ Piece.Black;
        var mover = p.Board[m.From];
        var moverKind = Piece.Kind(mover);
        var moverName = Piece.Name(m.Promo != 0 ? m.Promo : moverKind);
        var gain = scored.Score - baseline;
        var loss = best - scored.Score;
        var capturedKind = p.CapturedKind(m);
        var targetDefendedBefore = capturedKind != 0 && p.AttackersOf(m.To, them).Count > 0;

        if (scored.Score >= Search.Mate - 100)
        {
            var n = (Search.Mate - scored.Score + 1) / 2;
            return new Insight("mate", n <= 1 ? "Checkmate" : $"Mate in {n}",
                n <= 1 ? "No escape." : "Forced.",
                [new Arrow(Sq.Name(m.From), Sq.Name(m.To), "idea")], Math.Max(1, line.Count));
        }

        if (scored.Score <= -Search.Mate + 100)
        {
            var reply = line.Count > 1 ? line[1] : Move.Null;
            return new Insight("allows-mate", "Allows mate", "They mate.",
                reply.IsNull ? [] : [new Arrow(Sq.Name(reply.From), Sq.Name(reply.To), "danger")], Math.Max(1, line.Count));
        }

        p.Make(m);
        try
        {
            // Fork: the moved piece hits two things that are worth more than it, unguarded, or the king.
            if (gain >= 150 || loss <= 30)
            {
                var targets = p.AttacksFrom(m.To)
                    .Where(t => p.Board[t] != Piece.None && Piece.Color(p.Board[t]) == them)
                    .Where(t => Piece.Kind(p.Board[t]) == Piece.King
                        || Piece.Value(Piece.Kind(p.Board[t])) > Piece.Value(Piece.Kind(p.Board[m.To]))
                        || p.AttackersOf(t, them).Count == 0)
                    .Where(t => Piece.Kind(p.Board[t]) != Piece.Pawn)
                    .ToList();
                var wins = line.Skip(1).Select((mv, i) => (mv, i)).FirstOrDefault(x => x.i % 2 == 1 && targets.Contains(x.mv.To));
                if (targets.Count >= 2 && gain >= 150 && wins.mv != default)
                {
                    var names = targets.Select(t => Piece.Name(Piece.Kind(p.Board[t]))).ToList();
                    return new Insight("fork", "Fork",
                        $"{Cap(moverName)} hits {Join(names)}.",
                        targets.Select(t => new Arrow(Sq.Name(m.To), Sq.Name(t), "attack")).ToList(), wins.i + 2);
                }
            }

            // A pin or a skewer along the line the moved piece now controls.
            if (moverKind is Piece.Bishop or Piece.Rook or Piece.Queen && loss <= 60)
            {
                var ray = FindPinOrSkewer(p, m.To, them);
                if (ray is { } r && (gain >= 100 || Piece.Kind(p.Board[r.back]) == Piece.King))
                {
                    var front = Piece.Name(Piece.Kind(p.Board[r.front]));
                    var back = Piece.Name(Piece.Kind(p.Board[r.back]));
                    var arrows = new List<Arrow> { new(Sq.Name(m.To), Sq.Name(r.front), "attack"), new(Sq.Name(r.front), Sq.Name(r.back), "xray") };
                    if (r.skewer)
                    {
                        return new Insight("skewer", "Skewer", $"{Cap(front)} moves, {back} falls.", arrows, Math.Max(1, line.Count));
                    }

                    return new Insight("pin", "Pin",
                        $"{Cap(front)} is stuck in front of the {back}.", arrows, Math.Max(1, line.Count));
                }
            }
        }
        finally
        {
            p.Unmake();
        }

        // Remove the defender: the captured piece was the only guard of another piece we attack, which is loose after it.
        if (capturedKind != 0 && gain >= 150)
        {
            var guarded = p.AttacksFrom(m.To)
                .Where(t => p.Board[t] != Piece.None && Piece.Color(p.Board[t]) == them && Piece.Kind(p.Board[t]) != Piece.King)
                .Where(t => p.AttackersOf(t, them).Count == 1 && p.AttackersOf(t, us).Any(a => a != m.From))
                .OrderByDescending(t => Piece.Value(Piece.Kind(p.Board[t])))
                .ToList();
            if (guarded.Count > 0)
            {
                var victimSquare = guarded[0];
                var guardName = Piece.Name(capturedKind);
                var victim = Piece.Name(Piece.Kind(p.Board[victimSquare]));
                var reveal = line.Select((mv, i) => (mv, i)).FirstOrDefault(x => x.i > 0 && x.mv.To == victimSquare).i;
                return new Insight("defender", "Remove the defender",
                    $"{Cap(guardName)} guarded the {victim}.",
                    [new Arrow(Sq.Name(m.From), Sq.Name(m.To), "attack"), new Arrow(Sq.Name(m.To), Sq.Name(victimSquare), "xray")],
                    reveal > 0 ? reveal + 1 : Math.Max(1, line.Count));
            }
        }

        if (capturedKind != 0 && !targetDefendedBefore && loss <= 60)
        {
            return new Insight("free", "Free piece",
                $"Unguarded {Piece.Name(capturedKind)}.",
                [new Arrow(Sq.Name(m.From), Sq.Name(m.To), "attack")], 1);
        }

        if (MateThreat(p, m) && loss <= 60)
        {
            return new Insight("mate-threat", "Mate threat", "Mate next.",
                [new Arrow(Sq.Name(m.From), Sq.Name(m.To), "idea")], 1);
        }

        if (loss > 150 && line.Count >= 2)
        {
            var reply = line[1];
            var lostKind = PieceAt(p, line, 1);
            var losesMaterial = scored.Score < baseline - 100;
            if (!losesMaterial)
            {
                return new Insight("missed", "Better move exists", "", [], 0);
            }

            if (capturedKind != 0)
            {
                return new Insight("poisoned", "Poisoned capture",
                    "Bait.",
                    [new Arrow(Sq.Name(reply.From), Sq.Name(reply.To), "danger")], 2);
            }

            if (lostKind != 0)
            {
                var wasLoose = IsLoose(p, reply.To, us);
                return new Insight(wasLoose ? "ignores" : "hangs", wasLoose ? "Ignores the threat" : "Leaves a piece loose",
                    wasLoose
                        ? $"{Cap(Piece.Name(lostKind))} still hangs."
                        : $"{Cap(Piece.Name(lostKind))} hangs.",
                    [new Arrow(Sq.Name(reply.From), Sq.Name(reply.To), "danger")], 2);
            }

            return new Insight("weak", "Loses ground", "",
                [new Arrow(Sq.Name(reply.From), Sq.Name(reply.To), "danger")], 2);
        }

        if (loss <= 60)
        {
            var saved = SavedPiece(p, m);
            if (saved >= 0)
            {
                return new Insight("protects", "Saves a piece",
                    $"{Cap(Piece.Name(Piece.Kind(p.Board[saved] == Piece.None ? mover : p.Board[saved])))} safe.",
                    [new Arrow(Sq.Name(m.From), Sq.Name(m.To), "guard")], 0);
            }
        }

        return null;
    }

    private static string ThreatWhy(Position them, ScoredMove s)
    {
        var m = s.Move;
        var piece = Piece.Name(Piece.Kind(them.Board[m.From]));
        if (s.Score >= Search.Mate - 100)
        {
            return $"Their {piece} mates.";
        }

        var captured = them.CapturedKind(m);
        if (captured != 0)
        {
            var guarded = them.AttackersOf(m.To, them.SideToMove ^ Piece.Black).Count > 0;
            return guarded
                ? $"Their {piece} wins your {Piece.Name(captured)}."
                : $"Their {piece} takes your {Piece.Name(captured)}.";
        }

        return $"Their {piece} wins material.";
    }

    private static int PieceAt(Position p, List<Move> line, int index)
    {
        var copy = p.Clone();
        for (var i = 0; i < index; i++)
        {
            copy.Make(line[i]);
        }

        return copy.CapturedKind(line[index]);
    }

    public static List<string> LooseSquares(Position p)
    {
        var result = new List<string>();
        for (var s = 0; s < 64; s++)
        {
            var piece = p.Board[s];
            if (piece != Piece.None && IsLoose(p, s, Piece.Color(piece)))
            {
                result.Add(Sq.Name(s));
            }
        }

        return result;
    }

    // A piece is loose when the other side attacks it and it is guarded less than it is attacked, or by a cheaper attacker.
    public static bool IsLoose(Position p, int square, int owner)
    {
        var piece = p.Board[square];
        if (piece == Piece.None || Piece.Color(piece) != owner || Piece.Kind(piece) == Piece.King)
        {
            return false;
        }

        var attackers = p.AttackersOf(square, owner ^ Piece.Black);
        if (attackers.Count == 0)
        {
            return false;
        }

        var defenders = p.AttackersOf(square, owner);
        var cheapest = attackers.Min(a => Piece.Value(Piece.Kind(p.Board[a])));
        return defenders.Count == 0 || cheapest < Piece.Value(Piece.Kind(piece));
    }

    private static int SavedPiece(Position p, Move m)
    {
        var us = p.SideToMove;
        // Saving a pawn, or taking the attacker, is not what this label is for.
        if (p.IsCapture(m))
        {
            return -1;
        }

        var looseBefore = Enumerable.Range(0, 64).Where(s => IsLoose(p, s, us) && Piece.Kind(p.Board[s]) != Piece.Pawn).ToList();
        if (looseBefore.Count == 0)
        {
            return -1;
        }

        p.Make(m);
        try
        {
            foreach (var s in looseBefore)
            {
                var now = s == m.From ? m.To : s;
                if (!IsLoose(p, now, us))
                {
                    return now;
                }
            }
        }
        finally
        {
            p.Unmake();
        }

        return -1;
    }

    private static bool MateThreat(Position p, Move m)
    {
        p.Make(m);
        try
        {
            if (p.InCheck())
            {
                return false;
            }

            p.Make(Move.Null);
            try
            {
                foreach (var next in p.LegalMoves())
                {
                    p.Make(next);
                    var mate = p.InCheck() && p.LegalMoves().Count == 0;
                    p.Unmake();
                    if (mate)
                    {
                        return true;
                    }
                }
            }
            finally
            {
                p.Unmake();
            }
        }
        finally
        {
            p.Unmake();
        }

        return false;
    }

    private static (int front, int back, bool skewer)? FindPinOrSkewer(Position p, int from, int them)
    {
        var kind = Piece.Kind(p.Board[from]);
        var dirs = kind switch
        {
            Piece.Bishop => new[] { 9, 7, -7, -9 },
            Piece.Rook => new[] { 8, 1, -1, -8 },
            _ => new[] { 9, 7, -7, -9, 8, 1, -1, -8 },
        };
        foreach (var dir in dirs)
        {
            var s = from;
            var front = -1;
            while (true)
            {
                var next = s + dir;
                if (next is < 0 or >= 64 || Math.Abs(Sq.File(next) - Sq.File(s)) > 1)
                {
                    break;
                }

                s = next;
                if (p.Board[s] == Piece.None)
                {
                    continue;
                }

                if (Piece.Color(p.Board[s]) != them)
                {
                    break;
                }

                if (front < 0)
                {
                    front = s;
                    continue;
                }

                var frontValue = Piece.Value(Piece.Kind(p.Board[front]));
                var backValue = Piece.Value(Piece.Kind(p.Board[s]));
                var moverValue = Piece.Value(kind);
                if (backValue > frontValue && Piece.Kind(p.Board[front]) != Piece.Pawn)
                {
                    return (front, s, false);
                }

                if (frontValue > backValue && Piece.Kind(p.Board[front]) is Piece.King or Piece.Queen && backValue >= moverValue - 200)
                {
                    return (front, s, true);
                }

                break;
            }
        }

        return null;
    }

    private static string Join(List<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };

    private static string Cap(string word) => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];
}
