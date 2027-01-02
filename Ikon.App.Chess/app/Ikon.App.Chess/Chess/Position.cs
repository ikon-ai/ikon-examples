namespace Chess;

// Squares are 0..63 with a1 = 0 and h8 = 63. A piece is its kind (1..6) plus 8 for black.
public static class Piece
{
    public const int None = 0;
    public const int Pawn = 1;
    public const int Knight = 2;
    public const int Bishop = 3;
    public const int Rook = 4;
    public const int Queen = 5;
    public const int King = 6;
    public const int Black = 8;

    public static int Kind(int piece) => piece & 7;

    public static int Color(int piece) => piece & Black;

    public static bool IsWhite(int piece) => piece != None && (piece & Black) == 0;

    public static int Value(int kind) => kind switch
    {
        Pawn => 100,
        Knight => 320,
        Bishop => 330,
        Rook => 500,
        Queen => 900,
        King => 20000,
        _ => 0,
    };

    public static string Name(int kind) => kind switch
    {
        Pawn => "pawn",
        Knight => "knight",
        Bishop => "bishop",
        Rook => "rook",
        Queen => "queen",
        King => "king",
        _ => "piece",
    };

    public static char Letter(int piece)
    {
        var c = (piece & 7) switch
        {
            Pawn => 'p',
            Knight => 'n',
            Bishop => 'b',
            Rook => 'r',
            Queen => 'q',
            King => 'k',
            _ => '?',
        };
        return Color(piece) == Black ? c : char.ToUpperInvariant(c);
    }

    public static int FromLetter(char c)
    {
        var kind = char.ToLowerInvariant(c) switch
        {
            'p' => Pawn,
            'n' => Knight,
            'b' => Bishop,
            'r' => Rook,
            'q' => Queen,
            'k' => King,
            _ => None,
        };
        if (kind == None)
        {
            return None;
        }

        return char.IsLower(c) ? kind | Black : kind;
    }
}

public static class Sq
{
    public static int File(int s) => s & 7;

    public static int Rank(int s) => s >> 3;

    public static string Name(int s) => $"{(char)('a' + File(s))}{(char)('1' + Rank(s))}";

    public static int Parse(string name) => (name[1] - '1') * 8 + (name[0] - 'a');
}

public readonly record struct Move(int From, int To, int Promo = 0)
{
    public static readonly Move Null = new(-1, -1);

    public bool IsNull => From < 0;

    public string Uci => IsNull ? "0000" : Sq.Name(From) + Sq.Name(To) + (Promo != 0 ? char.ToLowerInvariant(Piece.Letter(Promo)).ToString() : "");

    public static Move ParseUci(string uci)
    {
        var promo = uci.Length > 4 ? Piece.FromLetter(char.ToLowerInvariant(uci[4])) & 7 : 0;
        return new Move(Sq.Parse(uci[..2]), Sq.Parse(uci[2..4]), promo);
    }
}

public sealed class Position
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private static readonly int[] KnightSteps = [17, 15, 10, 6, -6, -10, -15, -17];
    private static readonly int[] KingSteps = [9, 8, 7, 1, -1, -7, -8, -9];
    private static readonly int[] DiagonalDirs = [9, 7, -7, -9];
    private static readonly int[] StraightDirs = [8, 1, -1, -8];

    private readonly Stack<Undo> _undo = new();

    public int[] Board { get; } = new int[64];
    public bool WhiteToMove { get; private set; } = true;
    public int Castling { get; private set; }
    public int EnPassant { get; private set; } = -1;
    public int HalfMove { get; private set; }
    public int FullMove { get; private set; } = 1;

    public int SideToMove => WhiteToMove ? 0 : Piece.Black;

    public static Position FromFen(string fen)
    {
        var p = new Position();
        var parts = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rank = 7;
        var file = 0;
        foreach (var c in parts[0])
        {
            if (c == '/')
            {
                rank--;
                file = 0;
            }
            else if (char.IsDigit(c))
            {
                file += c - '0';
            }
            else
            {
                p.Board[rank * 8 + file] = Piece.FromLetter(c);
                file++;
            }
        }

        p.WhiteToMove = parts.Length < 2 || parts[1] == "w";
        p.Castling = 0;
        if (parts.Length > 2)
        {
            foreach (var c in parts[2])
            {
                p.Castling |= c switch { 'K' => 1, 'Q' => 2, 'k' => 4, 'q' => 8, _ => 0 };
            }
        }

        p.EnPassant = parts.Length > 3 && parts[3] != "-" ? Sq.Parse(parts[3]) : -1;
        p.HalfMove = parts.Length > 4 && int.TryParse(parts[4], out var h) ? h : 0;
        p.FullMove = parts.Length > 5 && int.TryParse(parts[5], out var f) ? f : 1;
        return p;
    }

    public Position Clone() => FromFen(ToFen());

    public string ToFen()
    {
        var sb = new StringBuilder();
        for (var rank = 7; rank >= 0; rank--)
        {
            var empty = 0;
            for (var file = 0; file < 8; file++)
            {
                var piece = Board[rank * 8 + file];
                if (piece == Piece.None)
                {
                    empty++;
                    continue;
                }

                if (empty > 0)
                {
                    sb.Append(empty);
                    empty = 0;
                }

                sb.Append(Piece.Letter(piece));
            }

            if (empty > 0)
            {
                sb.Append(empty);
            }

            if (rank > 0)
            {
                sb.Append('/');
            }
        }

        sb.Append(WhiteToMove ? " w " : " b ");
        var castle = (Castling & 1) != 0 ? "K" : "";
        castle += (Castling & 2) != 0 ? "Q" : "";
        castle += (Castling & 4) != 0 ? "k" : "";
        castle += (Castling & 8) != 0 ? "q" : "";
        sb.Append(castle.Length == 0 ? "-" : castle);
        sb.Append(' ').Append(EnPassant >= 0 ? Sq.Name(EnPassant) : "-");
        sb.Append(' ').Append(HalfMove).Append(' ').Append(FullMove);
        return sb.ToString();
    }

    // The placement and side to move only, which is what a repetition compares.
    public string Key()
    {
        var fen = ToFen();
        var parts = fen.Split(' ');
        return $"{parts[0]} {parts[1]} {parts[2]} {parts[3]}";
    }

    public int KingSquare(int color)
    {
        var king = Piece.King | color;
        for (var s = 0; s < 64; s++)
        {
            if (Board[s] == king)
            {
                return s;
            }
        }

        return -1;
    }

    public bool InCheck() => InCheck(SideToMove);

    public bool InCheck(int color)
    {
        var king = KingSquare(color);
        return king >= 0 && IsAttacked(king, color ^ Piece.Black);
    }

    public bool IsAttacked(int square, int byColor) => AttackersOf(square, byColor, firstOnly: true).Count > 0;

    // Every piece of byColor that attacks the square, as squares; x-rays are not included.
    public List<int> AttackersOf(int square, int byColor, bool firstOnly = false)
    {
        var result = new List<int>();
        var file = Sq.File(square);
        var rank = Sq.Rank(square);

        // Pawns attack diagonally forward, so look one rank behind the square from the attacker's side.
        var pawnRank = byColor == 0 ? rank - 1 : rank + 1;
        if (pawnRank is >= 0 and < 8)
        {
            foreach (var df in new[] { -1, 1 })
            {
                var f = file + df;
                if (f is >= 0 and < 8 && Board[pawnRank * 8 + f] == (Piece.Pawn | byColor))
                {
                    result.Add(pawnRank * 8 + f);
                    if (firstOnly)
                    {
                        return result;
                    }
                }
            }
        }

        foreach (var step in KnightSteps)
        {
            var t = square + step;
            if (t is >= 0 and < 64 && Math.Abs(Sq.File(t) - file) <= 2 && Board[t] == (Piece.Knight | byColor))
            {
                result.Add(t);
                if (firstOnly)
                {
                    return result;
                }
            }
        }

        foreach (var step in KingSteps)
        {
            var t = square + step;
            if (t is >= 0 and < 64 && Math.Abs(Sq.File(t) - file) <= 1 && Board[t] == (Piece.King | byColor))
            {
                result.Add(t);
                if (firstOnly)
                {
                    return result;
                }
            }
        }

        if (ScanRays(square, DiagonalDirs, Piece.Bishop | byColor, Piece.Queen | byColor, result, firstOnly) && firstOnly)
        {
            return result;
        }

        ScanRays(square, StraightDirs, Piece.Rook | byColor, Piece.Queen | byColor, result, firstOnly);
        return result;
    }

    // The squares a piece on this square attacks (for any piece, ignoring whose move it is).
    public List<int> AttacksFrom(int square)
    {
        var result = new List<int>();
        var piece = Board[square];
        var kind = Piece.Kind(piece);
        var file = Sq.File(square);
        switch (kind)
        {
            case Piece.Pawn:
            {
                var dir = Piece.Color(piece) == 0 ? 8 : -8;
                foreach (var df in new[] { -1, 1 })
                {
                    var t = square + dir + df;
                    if (t is >= 0 and < 64 && Math.Abs(Sq.File(t) - file) == 1)
                    {
                        result.Add(t);
                    }
                }

                break;
            }
            case Piece.Knight:
                foreach (var step in KnightSteps)
                {
                    var t = square + step;
                    if (t is >= 0 and < 64 && Math.Abs(Sq.File(t) - file) <= 2)
                    {
                        result.Add(t);
                    }
                }

                break;
            case Piece.King:
                foreach (var step in KingSteps)
                {
                    var t = square + step;
                    if (t is >= 0 and < 64 && Math.Abs(Sq.File(t) - file) <= 1)
                    {
                        result.Add(t);
                    }
                }

                break;
            case Piece.Bishop:
                SlideTargets(square, DiagonalDirs, result);
                break;
            case Piece.Rook:
                SlideTargets(square, StraightDirs, result);
                break;
            case Piece.Queen:
                SlideTargets(square, DiagonalDirs, result);
                SlideTargets(square, StraightDirs, result);
                break;
        }

        return result;
    }

    public List<Move> LegalMoves()
    {
        var pseudo = PseudoMoves(capturesOnly: false);
        var legal = new List<Move>(pseudo.Count);
        var mover = SideToMove;
        foreach (var m in pseudo)
        {
            Make(m);
            if (!InCheck(mover))
            {
                legal.Add(m);
            }

            Unmake();
        }

        return legal;
    }

    public List<Move> PseudoMoves(bool capturesOnly)
    {
        var moves = new List<Move>(48);
        var us = SideToMove;
        var them = us ^ Piece.Black;
        for (var s = 0; s < 64; s++)
        {
            var piece = Board[s];
            if (piece == Piece.None || Piece.Color(piece) != us)
            {
                continue;
            }

            var kind = Piece.Kind(piece);
            if (kind == Piece.Pawn)
            {
                AddPawnMoves(s, us, them, capturesOnly, moves);
                continue;
            }

            foreach (var t in AttacksFrom(s))
            {
                var target = Board[t];
                if (target == Piece.None)
                {
                    if (!capturesOnly)
                    {
                        moves.Add(new Move(s, t));
                    }
                }
                else if (Piece.Color(target) == them)
                {
                    moves.Add(new Move(s, t));
                }
            }

            if (kind == Piece.King && !capturesOnly)
            {
                AddCastling(s, us, them, moves);
            }
        }

        return moves;
    }

    public bool IsCapture(Move m) => Board[m.To] != Piece.None || (Piece.Kind(Board[m.From]) == Piece.Pawn && m.To == EnPassant);

    public int CapturedKind(Move m)
    {
        if (Board[m.To] != Piece.None)
        {
            return Piece.Kind(Board[m.To]);
        }

        return Piece.Kind(Board[m.From]) == Piece.Pawn && m.To == EnPassant ? Piece.Pawn : 0;
    }

    public void Make(Move m)
    {
        if (m.IsNull)
        {
            _undo.Push(new Undo(m, Piece.None, Castling, EnPassant, HalfMove, -1));
            EnPassant = -1;
            WhiteToMove = !WhiteToMove;
            return;
        }

        var piece = Board[m.From];
        var kind = Piece.Kind(piece);
        var us = Piece.Color(piece);
        var captured = Board[m.To];
        var captureSquare = m.To;
        if (kind == Piece.Pawn && m.To == EnPassant && captured == Piece.None)
        {
            captureSquare = us == 0 ? m.To - 8 : m.To + 8;
            captured = Board[captureSquare];
        }

        _undo.Push(new Undo(m, captured, Castling, EnPassant, HalfMove, captureSquare));

        Board[captureSquare] = Piece.None;
        Board[m.From] = Piece.None;
        Board[m.To] = m.Promo != 0 ? m.Promo | us : piece;

        if (kind == Piece.King && Math.Abs(m.To - m.From) == 2)
        {
            var (rookFrom, rookTo) = m.To > m.From ? (m.From + 3, m.From + 1) : (m.From - 4, m.From - 1);
            Board[rookTo] = Board[rookFrom];
            Board[rookFrom] = Piece.None;
        }

        EnPassant = kind == Piece.Pawn && Math.Abs(m.To - m.From) == 16 ? (m.From + m.To) / 2 : -1;
        Castling &= CastleMask(m.From) & CastleMask(m.To);
        HalfMove = kind == Piece.Pawn || captured != Piece.None ? 0 : HalfMove + 1;
        if (!WhiteToMove)
        {
            FullMove++;
        }

        WhiteToMove = !WhiteToMove;
    }

    public void Unmake()
    {
        var u = _undo.Pop();
        WhiteToMove = !WhiteToMove;
        Castling = u.Castling;
        EnPassant = u.EnPassant;
        HalfMove = u.HalfMove;
        if (u.Move.IsNull)
        {
            return;
        }

        if (!WhiteToMove)
        {
            FullMove--;
        }

        var m = u.Move;
        var moved = Board[m.To];
        var us = Piece.Color(moved);
        Board[m.From] = m.Promo != 0 ? Piece.Pawn | us : moved;
        Board[m.To] = Piece.None;
        if (u.CaptureSquare >= 0)
        {
            Board[u.CaptureSquare] = u.Captured;
        }

        if (Piece.Kind(moved) == Piece.King && Math.Abs(m.To - m.From) == 2)
        {
            var (rookFrom, rookTo) = m.To > m.From ? (m.From + 3, m.From + 1) : (m.From - 4, m.From - 1);
            Board[rookFrom] = Board[rookTo];
            Board[rookTo] = Piece.None;
        }
    }

    public string San(Move m)
    {
        var piece = Board[m.From];
        var kind = Piece.Kind(piece);
        string san;
        if (kind == Piece.King && Math.Abs(m.To - m.From) == 2)
        {
            san = m.To > m.From ? "O-O" : "O-O-O";
        }
        else
        {
            var capture = IsCapture(m);
            var sb = new StringBuilder();
            if (kind == Piece.Pawn)
            {
                if (capture)
                {
                    sb.Append((char)('a' + Sq.File(m.From)));
                }
            }
            else
            {
                sb.Append(char.ToUpperInvariant(Piece.Letter(piece)));
                var others = LegalMoves().Where(o => o.To == m.To && o.From != m.From && Board[o.From] == piece).ToList();
                if (others.Count > 0)
                {
                    var sameFile = others.Any(o => Sq.File(o.From) == Sq.File(m.From));
                    var sameRank = others.Any(o => Sq.Rank(o.From) == Sq.Rank(m.From));
                    if (!sameFile)
                    {
                        sb.Append((char)('a' + Sq.File(m.From)));
                    }
                    else if (!sameRank)
                    {
                        sb.Append((char)('1' + Sq.Rank(m.From)));
                    }
                    else
                    {
                        sb.Append(Sq.Name(m.From));
                    }
                }
            }

            if (capture)
            {
                sb.Append('x');
            }

            sb.Append(Sq.Name(m.To));
            if (m.Promo != 0)
            {
                sb.Append('=').Append(char.ToUpperInvariant(Piece.Letter(m.Promo)));
            }

            san = sb.ToString();
        }

        Make(m);
        if (InCheck())
        {
            san += LegalMoves().Count == 0 ? "#" : "+";
        }

        Unmake();
        return san;
    }

    public GameStatus Status(IReadOnlyCollection<string>? history = null)
    {
        if (LegalMoves().Count == 0)
        {
            return InCheck() ? GameStatus.Checkmate : GameStatus.Stalemate;
        }

        if (HalfMove >= 100)
        {
            return GameStatus.FiftyMoves;
        }

        if (history != null)
        {
            var key = Key();
            if (history.Count(k => k == key) >= 3)
            {
                return GameStatus.Repetition;
            }
        }

        return InsufficientMaterial() ? GameStatus.InsufficientMaterial : GameStatus.Playing;
    }

    private bool InsufficientMaterial()
    {
        var minors = 0;
        for (var s = 0; s < 64; s++)
        {
            var kind = Piece.Kind(Board[s]);
            if (kind is Piece.Pawn or Piece.Rook or Piece.Queen)
            {
                return false;
            }

            if (kind is Piece.Knight or Piece.Bishop)
            {
                minors++;
            }
        }

        return minors <= 1;
    }

    private static int CastleMask(int square) => square switch
    {
        0 => ~2,
        7 => ~1,
        4 => ~3,
        56 => ~8,
        63 => ~4,
        60 => ~12,
        _ => ~0,
    };

    private bool ScanRays(int square, int[] dirs, int piece1, int piece2, List<int> result, bool firstOnly)
    {
        foreach (var dir in dirs)
        {
            var s = square;
            while (true)
            {
                var next = s + dir;
                if (next is < 0 or >= 64 || Math.Abs(Sq.File(next) - Sq.File(s)) > 1)
                {
                    break;
                }

                s = next;
                var p = Board[s];
                if (p == Piece.None)
                {
                    continue;
                }

                if (p == piece1 || p == piece2)
                {
                    result.Add(s);
                    if (firstOnly)
                    {
                        return true;
                    }
                }

                break;
            }
        }

        return result.Count > 0;
    }

    private void SlideTargets(int square, int[] dirs, List<int> result)
    {
        foreach (var dir in dirs)
        {
            var s = square;
            while (true)
            {
                var next = s + dir;
                if (next is < 0 or >= 64 || Math.Abs(Sq.File(next) - Sq.File(s)) > 1)
                {
                    break;
                }

                s = next;
                result.Add(s);
                if (Board[s] != Piece.None)
                {
                    break;
                }
            }
        }
    }

    private void AddPawnMoves(int s, int us, int them, bool capturesOnly, List<Move> moves)
    {
        var dir = us == 0 ? 8 : -8;
        var startRank = us == 0 ? 1 : 6;
        var lastRank = us == 0 ? 7 : 0;
        var one = s + dir;
        if (!capturesOnly && one is >= 0 and < 64 && Board[one] == Piece.None)
        {
            AddPawnMove(s, one, lastRank, moves);
            var two = one + dir;
            if (Sq.Rank(s) == startRank && Board[two] == Piece.None)
            {
                moves.Add(new Move(s, two));
            }
        }

        foreach (var df in new[] { -1, 1 })
        {
            var t = s + dir + df;
            if (t is < 0 or >= 64 || Math.Abs(Sq.File(t) - Sq.File(s)) != 1)
            {
                continue;
            }

            if ((Board[t] != Piece.None && Piece.Color(Board[t]) == them) || t == EnPassant)
            {
                AddPawnMove(s, t, lastRank, moves);
            }
        }

        // Promotion by a push changes the material as much as a capture, so quiescence wants it too.
        if (capturesOnly && one is >= 0 and < 64 && Sq.Rank(one) == lastRank && Board[one] == Piece.None)
        {
            moves.Add(new Move(s, one, Piece.Queen));
        }
    }

    private static void AddPawnMove(int from, int to, int lastRank, List<Move> moves)
    {
        if (Sq.Rank(to) == lastRank)
        {
            moves.Add(new Move(from, to, Piece.Queen));
            moves.Add(new Move(from, to, Piece.Rook));
            moves.Add(new Move(from, to, Piece.Bishop));
            moves.Add(new Move(from, to, Piece.Knight));
        }
        else
        {
            moves.Add(new Move(from, to));
        }
    }

    private void AddCastling(int s, int us, int them, List<Move> moves)
    {
        var home = us == 0 ? 4 : 60;
        if (s != home || IsAttacked(s, them))
        {
            return;
        }

        var kingSide = us == 0 ? 1 : 4;
        var queenSide = us == 0 ? 2 : 8;
        if ((Castling & kingSide) != 0 && Board[s + 1] == Piece.None && Board[s + 2] == Piece.None
            && Board[s + 3] == (Piece.Rook | us) && !IsAttacked(s + 1, them) && !IsAttacked(s + 2, them))
        {
            moves.Add(new Move(s, s + 2));
        }

        if ((Castling & queenSide) != 0 && Board[s - 1] == Piece.None && Board[s - 2] == Piece.None && Board[s - 3] == Piece.None
            && Board[s - 4] == (Piece.Rook | us) && !IsAttacked(s - 1, them) && !IsAttacked(s - 2, them))
        {
            moves.Add(new Move(s, s - 2));
        }
    }

    private readonly record struct Undo(Move Move, int Captured, int Castling, int EnPassant, int HalfMove, int CaptureSquare);
}

public enum GameStatus
{
    Playing,
    Checkmate,
    Stalemate,
    FiftyMoves,
    Repetition,
    InsufficientMaterial,
}
