using Chess;

public sealed record Ability(string Chapter, string Text, DateTime At);

// What a person keeps between visits. Stored whole as JSON, so every member has a default.
public sealed record Profile
{
    public string Theme { get; init; } = "night";
    public string Help { get; init; } = "full";
    public Dictionary<string, int> ChapterSteps { get; init; } = [];
    public List<Ability> Abilities { get; init; } = [];
    public MistakeProfile Mistakes { get; init; } = new();
    public int Games { get; init; }
    public int Wins { get; init; }
    public string LastOpponent { get; init; } = "architect";
    public int LastLevel { get; init; } = 2;
    public string LastColor { get; init; } = "white";
    public bool HelpHintDismissed { get; init; }
    // The soft light on the squares (stored under its first name, Lights) and the rays, each switched on its own.
    public bool Lights { get; init; } = true;
    public bool Lines { get; init; } = true;
    // A dropped move first shows what it causes, then plays itself; off plays it at once.
    public bool Preview { get; init; }
    // The last day the person came (UTC), which the clean-up reads from when this was last saved
    public string SeenOn { get; init; } = "";
}

public sealed record PlayedMove(string Uci, string San, bool ByPlayer, string FenBefore);

// A game against the computer as it is stored, so a restart or a new deploy brings it back where it was.
public sealed record SavedGame(string OpponentId, int Level, bool PlayerWhite, string StartFen, List<string> Moves);

// One of the player's moves, graded when it was played, which the recap reads.
public sealed record MoveRecord(
    int Ply,
    string FenBefore,
    string Uci,
    string San,
    string Grade,
    int Score,
    string BestUci,
    string BestSan,
    int BestScore,
    Insight? Played,
    Insight? Best,
    List<LineStep> BestLine,
    List<LineStep> PlayedLine);

public sealed record Moment(string Kind, string Title, string Text, MoveRecord Record);

public enum GameKind
{
    Free,
    Puzzle,
    Goal,
    // A book line: the person plays their side's moves and the opponent answers from the book.
    Line,
}

public enum GameOutcome
{
    None,
    Won,
    Lost,
    Drawn,
    Solved,
    Missed,
}

public sealed class Game
{
    public required GameKind Kind { get; init; }
    public required Opponent Opponent { get; init; }
    public required int Level { get; init; }
    public required bool PlayerWhite { get; init; }
    public required string Help { get; set; }
    public required string StartFen { get; init; }
    public string? ChapterId { get; init; }
    public int StepIndex { get; init; }
    public Position Position { get; set; } = Position.FromFen(Position.StartFen);
    public List<string> Keys { get; } = [];
    public List<PlayedMove> Moves { get; } = [];
    public List<MoveRecord> Records { get; } = [];
    public PositionPack? Pack { get; set; }
    public string? PackJson { get; set; }
    public Dictionary<string, List<LineStep>> Likely { get; } = [];
    public bool Thinking { get; set; }
    public GameOutcome Outcome { get; set; }
    public string? Headline { get; set; }
    public string? Detail { get; set; }
    public List<Moment> Moments { get; set; } = [];
    public bool HelpUsed { get; set; }
    public int Attempts { get; set; }
    public BoardDemo? Demo { get; set; }
    public int DemoRun { get; set; }
    public int StartMaterial { get; init; }

    public bool PlayerToMove => Position.WhiteToMove == PlayerWhite;

    public bool Over => Outcome != GameOutcome.None;

    public int PlayerMoveCount => Moves.Count(m => m.ByPlayer);

    public string? LastMoveUci => Moves.Count > 0 ? Moves[^1].Uci : null;

    // Material from the player's side: pawn 1, minor 3, rook 5, queen 9.
    public static int Material(Position p, bool white)
    {
        var total = 0;
        for (var s = 0; s < 64; s++)
        {
            var piece = p.Board[s];
            if (piece == Piece.None)
            {
                continue;
            }

            var value = Piece.Kind(piece) switch
            {
                Piece.Pawn => 1,
                Piece.Knight or Piece.Bishop => 3,
                Piece.Rook => 5,
                Piece.Queen => 9,
                _ => 0,
            };
            total += Piece.IsWhite(piece) == white ? value : -value;
        }

        return total;
    }

    public int MaterialNow => Material(Position, PlayerWhite);

    // A plain-text reading of the board, for screen readers and for `ikon browse`.
    public string Summary()
    {
        var side = Position.WhiteToMove ? "White" : "Black";
        var last = Moves.Count > 0 ? $" Last move {Moves[^1].San}." : "";
        var whites = new List<string>();
        var blacks = new List<string>();
        for (var s = 0; s < 64; s++)
        {
            var piece = Position.Board[s];
            if (piece == Piece.None)
            {
                continue;
            }

            var letter = Piece.Kind(piece) == Piece.Pawn ? "" : char.ToUpperInvariant(Piece.Letter(piece)).ToString();
            (Piece.IsWhite(piece) ? whites : blacks).Add(letter + Sq.Name(s));
        }

        return $"Board: {side} to move.{last} White {string.Join(" ", whites)}. Black {string.Join(" ", blacks)}.";
    }
}

public static class Recap
{
    // Three moments worth a second look: the turning point, the best find and the chance that went by.
    public static List<Moment> Build(Game game)
    {
        var moments = new List<Moment>();
        var used = new HashSet<int>();
        var records = game.Records;

        var turning = records
            .Where(r => r.Grade is "blunder" or "risky")
            .OrderByDescending(r => Loss(r))
            .FirstOrDefault();
        if (turning != null)
        {
            moments.Add(new Moment("turning", "Turning point", turning.Best?.Label ?? "A better move", turning));
            used.Add(turning.Ply);
        }

        var find = records
            .Where(r => !used.Contains(r.Ply) && r.Grade is "best" or "good" && r.Played is { } i && IsIdea(i.Code))
            .OrderByDescending(r => r.Score)
            .FirstOrDefault();
        if (find != null)
        {
            moments.Add(new Moment("find", "Your find", find.Played!.Label, find));
            used.Add(find.Ply);
        }

        var chance = records
            .Where(r => !used.Contains(r.Ply) && r.Uci != r.BestUci && r.Best is { } i && IsIdea(i.Code) && Loss(r) >= 100)
            .OrderByDescending(r => Loss(r))
            .FirstOrDefault();
        if (chance != null)
        {
            moments.Add(new Moment("chance", "Missed chance", chance.Best!.Label, chance));
            used.Add(chance.Ply);
        }

        // Fill up to three with the next largest losses, so a short or clean game still has something to look at.
        foreach (var r in records.Where(r => !used.Contains(r.Ply) && Loss(r) >= 60).OrderByDescending(Loss))
        {
            if (moments.Count >= 3)
            {
                break;
            }

            moments.Add(new Moment("better", "A better move", r.Best?.Label ?? "Keeps more material", r));
            used.Add(r.Ply);
        }

        return moments;
    }

    public static bool IsIdea(string code) => code is "fork" or "pin" or "skewer" or "defender" or "free" or "mate" or "mate-threat";

    private static int Loss(MoveRecord r) => Math.Min(r.BestScore - r.Score, 2000);
}
