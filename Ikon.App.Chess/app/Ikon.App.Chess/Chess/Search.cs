namespace Chess;

// How an evaluation leans. The default is a plain, balanced evaluation; opponents change the weights.
public sealed record EvalStyle(
    double Material = 1.0,
    double KingPressure = 0.0,
    double Development = 0.0,
    double Mobility = 0.0,
    double Safety = 1.0)
{
    public static readonly EvalStyle Neutral = new();
}

public sealed record ScoredMove(Move Move, int Score, List<Move> Line);

public sealed class Search
{
    public const int Mate = 100000;

    // Piece-square tables from White's side, a1 first, in centipawns.
    private static readonly int[] PawnTable =
    [
        0, 0, 0, 0, 0, 0, 0, 0,
        5, 10, 10, -20, -20, 10, 10, 5,
        5, -5, -10, 0, 0, -10, -5, 5,
        0, 0, 0, 20, 20, 0, 0, 0,
        5, 5, 10, 25, 25, 10, 5, 5,
        10, 10, 20, 30, 30, 20, 10, 10,
        50, 50, 50, 50, 50, 50, 50, 50,
        0, 0, 0, 0, 0, 0, 0, 0,
    ];

    private static readonly int[] KnightTable =
    [
        -50, -40, -30, -30, -30, -30, -40, -50,
        -40, -20, 0, 5, 5, 0, -20, -40,
        -30, 5, 10, 15, 15, 10, 5, -30,
        -30, 0, 15, 20, 20, 15, 0, -30,
        -30, 5, 15, 20, 20, 15, 5, -30,
        -30, 0, 10, 15, 15, 10, 0, -30,
        -40, -20, 0, 0, 0, 0, -20, -40,
        -50, -40, -30, -30, -30, -30, -40, -50,
    ];

    private static readonly int[] BishopTable =
    [
        -20, -10, -10, -10, -10, -10, -10, -20,
        -10, 5, 0, 0, 0, 0, 5, -10,
        -10, 10, 10, 10, 10, 10, 10, -10,
        -10, 0, 10, 10, 10, 10, 0, -10,
        -10, 5, 5, 10, 10, 5, 5, -10,
        -10, 0, 5, 10, 10, 5, 0, -10,
        -10, 0, 0, 0, 0, 0, 0, -10,
        -20, -10, -10, -10, -10, -10, -10, -20,
    ];

    private static readonly int[] RookTable =
    [
        0, 0, 0, 5, 5, 0, 0, 0,
        -5, 0, 0, 0, 0, 0, 0, -5,
        -5, 0, 0, 0, 0, 0, 0, -5,
        -5, 0, 0, 0, 0, 0, 0, -5,
        -5, 0, 0, 0, 0, 0, 0, -5,
        -5, 0, 0, 0, 0, 0, 0, -5,
        5, 10, 10, 10, 10, 10, 10, 5,
        0, 0, 0, 0, 0, 0, 0, 0,
    ];

    private static readonly int[] QueenTable =
    [
        -20, -10, -10, -5, -5, -10, -10, -20,
        -10, 0, 5, 0, 0, 0, 0, -10,
        -10, 5, 5, 5, 5, 5, 0, -10,
        0, 0, 5, 5, 5, 5, 0, -5,
        -5, 0, 5, 5, 5, 5, 0, -5,
        -10, 0, 5, 5, 5, 5, 0, -10,
        -10, 0, 0, 0, 0, 0, 0, -10,
        -20, -10, -10, -5, -5, -10, -10, -20,
    ];

    private static readonly int[] KingTable =
    [
        20, 30, 10, 0, 0, 10, 30, 20,
        20, 20, 0, 0, 0, 0, 20, 20,
        -10, -20, -20, -20, -20, -20, -20, -10,
        -20, -30, -30, -40, -40, -30, -30, -20,
        -30, -40, -40, -50, -50, -40, -40, -30,
        -30, -40, -40, -50, -50, -40, -40, -30,
        -30, -40, -40, -50, -50, -40, -40, -30,
        -30, -40, -40, -50, -50, -40, -40, -30,
    ];

    private static readonly int[] KingEndTable =
    [
        -50, -30, -30, -30, -30, -30, -30, -50,
        -30, -30, 0, 0, 0, 0, -30, -30,
        -30, -10, 20, 30, 30, 20, -10, -30,
        -30, -10, 30, 40, 40, 30, -10, -30,
        -30, -10, 30, 40, 40, 30, -10, -30,
        -30, -10, 20, 30, 30, 20, -10, -30,
        -30, -20, -10, 0, 0, -10, -20, -30,
        -50, -40, -30, -20, -20, -30, -40, -50,
    ];

    private readonly EvalStyle _style;
    private readonly int _nodeLimit;
    private int _nodes;

    public Search(EvalStyle? style = null, int nodeLimit = 400_000)
    {
        _style = style ?? EvalStyle.Neutral;
        _nodeLimit = nodeLimit;
    }

    public bool Exhausted => _nodes >= _nodeLimit;

    // Scores every legal move to the depth given, from the mover's side, best first.
    // Each move gets a full window so its score is exact, which the coach needs to grade every move.
    public List<ScoredMove> ScoreAll(Position p, int depth)
    {
        var result = new List<ScoredMove>();
        foreach (var m in Ordered(p, p.LegalMoves()))
        {
            // Each move gets the whole budget, so a move late in the order is not graded by a cut-off search.
            _nodes = 0;
            var line = new List<Move>();
            p.Make(m);
            var score = -Negamax(p, depth - 1, -Mate - 1, Mate + 1, 1, line);
            p.Unmake();
            line.Insert(0, m);
            result.Add(new ScoredMove(m, score, line));
        }

        result.Sort((a, b) => b.Score.CompareTo(a.Score));
        return result;
    }

    public ScoredMove? Best(Position p, int depth)
    {
        _nodes = 0;
        ScoredMove? best = null;
        var alpha = -Mate - 1;
        foreach (var m in Ordered(p, p.LegalMoves()))
        {
            var line = new List<Move>();
            p.Make(m);
            var score = -Negamax(p, depth - 1, -Mate - 1, -alpha, 1, line);
            p.Unmake();
            if (best == null || score > best.Score)
            {
                line.Insert(0, m);
                best = new ScoredMove(m, score, line);
                alpha = Math.Max(alpha, score);
            }
        }

        return best;
    }

    // The evaluation from the side to move.
    public int Evaluate(Position p)
    {
        var white = 0;
        var nonPawn = 0;
        for (var s = 0; s < 64; s++)
        {
            var kind = Piece.Kind(p.Board[s]);
            if (kind is Piece.Knight or Piece.Bishop or Piece.Rook or Piece.Queen)
            {
                nonPawn += Piece.Value(kind);
            }
        }

        var endgame = nonPawn <= 2600;
        var whiteKing = p.KingSquare(0);
        var blackKing = p.KingSquare(Piece.Black);

        for (var s = 0; s < 64; s++)
        {
            var piece = p.Board[s];
            if (piece == Piece.None)
            {
                continue;
            }

            var kind = Piece.Kind(piece);
            var isWhite = Piece.IsWhite(piece);
            var tableSquare = isWhite ? s : (7 - Sq.Rank(s)) * 8 + Sq.File(s);
            var score = (int)(Piece.Value(kind) * _style.Material) + kind switch
            {
                Piece.Pawn => PawnTable[tableSquare],
                Piece.Knight => KnightTable[tableSquare],
                Piece.Bishop => BishopTable[tableSquare],
                Piece.Rook => RookTable[tableSquare],
                Piece.Queen => QueenTable[tableSquare],
                Piece.King => (int)((endgame ? KingEndTable[tableSquare] : KingTable[tableSquare]) * _style.Safety),
                _ => 0,
            };

            if (_style.KingPressure != 0 && kind != Piece.King && kind != Piece.Pawn)
            {
                var enemyKing = isWhite ? blackKing : whiteKing;
                if (enemyKing >= 0)
                {
                    var distance = Math.Max(Math.Abs(Sq.File(s) - Sq.File(enemyKing)), Math.Abs(Sq.Rank(s) - Sq.Rank(enemyKing)));
                    score += (int)((7 - distance) * 6 * _style.KingPressure);
                }
            }

            if (_style.Development != 0 && kind is Piece.Knight or Piece.Bishop)
            {
                var homeRank = isWhite ? 0 : 7;
                if (Sq.Rank(s) != homeRank)
                {
                    score += (int)(25 * _style.Development);
                }
            }

            if (_style.Mobility != 0 && kind is Piece.Bishop or Piece.Rook or Piece.Queen)
            {
                score += (int)(p.AttacksFrom(s).Count * 3 * _style.Mobility);
            }

            white += isWhite ? score : -score;
        }

        return p.WhiteToMove ? white : -white;
    }

    private int Negamax(Position p, int depth, int alpha, int beta, int ply, List<Move> line)
    {
        _nodes++;
        if (depth <= 0 || _nodes >= _nodeLimit)
        {
            return Quiesce(p, alpha, beta, 0);
        }

        var moves = p.LegalMoves();
        if (moves.Count == 0)
        {
            return p.InCheck() ? -Mate + ply : 0;
        }

        if (p.HalfMove >= 100)
        {
            return 0;
        }

        var bestLine = new List<Move>();
        var best = -Mate - 1;
        foreach (var m in Ordered(p, moves))
        {
            var child = new List<Move>();
            p.Make(m);
            // A check is answered one ply deeper so a forced line is not cut off just before it ends.
            var extend = p.InCheck() && ply < 8 ? 1 : 0;
            var score = -Negamax(p, depth - 1 + extend, -beta, -alpha, ply + 1, child);
            p.Unmake();
            if (score > best)
            {
                best = score;
                bestLine.Clear();
                bestLine.Add(m);
                bestLine.AddRange(child);
            }

            if (score > alpha)
            {
                alpha = score;
            }

            if (alpha >= beta)
            {
                break;
            }
        }

        line.Clear();
        line.AddRange(bestLine);
        return best;
    }

    private int Quiesce(Position p, int alpha, int beta, int qply)
    {
        _nodes++;
        var inCheck = p.InCheck();
        var stand = Evaluate(p);
        if (!inCheck)
        {
            if (stand >= beta)
            {
                return stand;
            }

            if (stand > alpha)
            {
                alpha = stand;
            }
        }

        if (qply > 8)
        {
            return stand;
        }

        var mover = p.SideToMove;
        var candidates = inCheck ? p.PseudoMoves(capturesOnly: false) : p.PseudoMoves(capturesOnly: true);
        var anyLegal = false;
        foreach (var m in Ordered(p, candidates))
        {
            p.Make(m);
            if (p.InCheck(mover))
            {
                p.Unmake();
                continue;
            }

            anyLegal = true;
            var score = -Quiesce(p, -beta, -alpha, qply + 1);
            p.Unmake();
            if (score >= beta)
            {
                return score;
            }

            if (score > alpha)
            {
                alpha = score;
            }
        }

        if (inCheck && !anyLegal)
        {
            return -Mate + 50;
        }

        return alpha;
    }

    private static IEnumerable<Move> Ordered(Position p, List<Move> moves)
    {
        return moves.OrderByDescending(m =>
        {
            var captured = p.CapturedKind(m);
            var score = captured != 0 ? 10 * Piece.Value(captured) - Piece.Value(Piece.Kind(p.Board[m.From])) / 10 + 10000 : 0;
            if (m.Promo == Piece.Queen)
            {
                score += 9000;
            }

            return score;
        });
    }
}
