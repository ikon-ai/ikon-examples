namespace Chess;

// The four steps of every chapter: watch the idea, use it in a game, spot it elsewhere, then alone.
public enum StepKind
{
    See,
    Use,
    Spot,
    Solo,
}

// Line is a book line in UCI from Fen, for the goal "line": the person plays their side's moves and the opponent answers from the book.
public sealed record CampaignStep(StepKind Kind, string Title, string Prompt, string Fen, string Goal, string Opponent = "collector", int MoveLimit = 0,
    IReadOnlyList<string>? Line = null, bool PlayBlack = false);

public sealed record Chapter(string Id, string Title, string Idea, string Motif, string Skill, string Key, IReadOnlyList<CampaignStep> Steps, string Section = "Basics");

public static class Campaign
{
    // A puzzle is solved by a move graded best or good that carries the chapter's motif; Goal names what a game step must reach.
    public static readonly IReadOnlyList<Chapter> Chapters =
    [
        new("protect", "Protect", "A piece that is attacked and not guarded is a gift.", "protects", "spotted a loose piece and saved it", "sky",
        [
            new(StepKind.See, "Watch", "Save the bishop.", "4k3/1ppp1ppp/p7/1B6/8/8/PPP2PPP/4K3 w - - 0 1", "puzzle"),
            new(StepKind.Use, "Play", "Lose nothing for eight moves.", Position.StartFen, "keep", "attacker", 8),
            new(StepKind.Spot, "Spot", "Something is in danger.", "4k3/ppp2ppp/3p4/4N3/8/8/PPP2PPP/4K3 w - - 0 1", "puzzle"),
            new(StepKind.Solo, "Alone", "Alone now.", "4k3/ppp2ppp/2n5/8/3Q4/8/PPP2PPP/4K3 w - - 0 1", "puzzle"),
        ]),
        new("fork", "Double attack", "One piece, two targets. They can only save one.", "fork", "found a fork without help", "amber",
        [
            new(StepKind.See, "Watch", "One move, two targets.", "r3k3/pp3ppp/8/1N6/8/8/PPP2PPP/4K3 w - - 0 1", "puzzle"),
            new(StepKind.Use, "Play", "Win something with a fork.", "r3k2r/ppp2ppp/2n5/1N6/8/8/PPP2PPP/R3K2R w KQkq - 0 1", "motif", "collector", 10),
            new(StepKind.Spot, "Spot", "Find the fork.", "r5k1/p5pp/1p6/8/8/8/PPP2PPP/3Q2K1 w - - 0 1", "puzzle"),
            new(StepKind.Solo, "Alone", "Alone now.", "2q3k1/5ppp/8/3N4/8/8/5PPP/6K1 w - - 0 1", "puzzle"),
        ]),
        new("defender", "Remove the defender", "If one piece holds everything together, take it.", "defender", "removed a defender without help", "violet",
        [
            new(StepKind.See, "Watch", "Take the guard first.", "6k1/5ppp/5n2/3b2B1/8/8/5PPP/3R2K1 w - - 0 1", "puzzle"),
            new(StepKind.Use, "Play", "Take a defender, win a piece.", "r3k2r/ppp2ppp/2n5/1B2b3/8/5N2/PPP2PPP/R3K2R w KQkq - 0 1", "motif", "architect", 10),
            new(StepKind.Spot, "Spot", "Find the lonely guard.", "6k1/ppp2ppp/2n5/1B2b3/8/5N2/PPP2PPP/6K1 w - - 0 1", "puzzle"),
            new(StepKind.Solo, "Alone", "Alone now.", "4k3/pp3ppp/2n5/1B2b3/8/8/PPP2PPP/4R1K1 w - - 0 1", "puzzle"),
        ]),
        new("mate", "Mating net", "Take away every square, then give check.", "mate", "delivered mate without help", "rose",
        [
            new(StepKind.See, "Watch", "Trap the king.", "6k1/5ppp/8/8/8/8/5PPP/3R2K1 w - - 0 1", "puzzle"),
            new(StepKind.Use, "Play", "Checkmate.", "8/8/4k3/8/8/8/8/Q5KR w - - 0 1", "mate", "architect", 20),
            new(StepKind.Spot, "Spot", "No room to breathe.", "6rk/6pp/8/6N1/8/8/8/6K1 w - - 0 1", "puzzle"),
            new(StepKind.Solo, "Alone", "Alone now.", "7k/R7/8/8/8/8/8/1R4K1 w - - 0 1", "puzzle"),
        ]),
        Opening("italian", "Italian Game", "Knights out, the bishop aims at the king's side, then two pawns take the centre.", "teal", false,
            "e2e4", "e7e5", "g1f3", "b8c6", "f1c4", "f8c5", "c2c3", "g8f6", "d2d4", "e5d4", "c3d4"),
        Opening("ruy-lopez", "Ruy Lopez", "Press on the knight that guards the centre pawn, castle, then bring the rook.", "teal", false,
            "e2e4", "e7e5", "g1f3", "b8c6", "f1b5", "a7a6", "b5a4", "g8f6", "e1g1", "f8e7", "f1e1"),
        Opening("queens-gambit", "Queen's Gambit", "Offer the c-pawn to win the centre.", "teal", false,
            "d2d4", "d7d5", "c2c4", "e7e6", "b1c3", "g8f6", "c1g5", "f8e7", "e2e3", "e8g8", "g1f3"),
        Opening("london", "London System", "The same calm setup against almost anything.", "teal", false,
            "d2d4", "d7d5", "c1f4", "g8f6", "e2e3", "e7e6", "g1f3", "c7c5", "c2c3", "b8c6", "b1d2"),
        Opening("sicilian", "Sicilian Defence", "As black: fight for the centre from the side, with a pawn on the queen's wing.", "teal", true,
            "e2e4", "c7c5", "g1f3", "d7d6", "d2d4", "c5d4", "f3d4", "g8f6", "b1c3", "a7a6"),
        Opening("french", "French Defence", "As black: two pawns side by side make a solid wall against white's centre.", "teal", true,
            "e2e4", "e7e6", "d2d4", "d7d5", "b1c3", "g8f6", "c1g5", "f8e7", "e4e5", "f6d7"),
        Opening("caro-kann", "Caro-Kann Defence", "As black: a quiet pawn first, then strike at the centre, and the bishop gets out.", "teal", true,
            "e2e4", "c7c6", "d2d4", "d7d5", "b1c3", "d5e4", "c3e4", "c8f5", "e4g3", "f5g6"),
        Opening("scandinavian", "Scandinavian Defence", "As black: hit white's centre pawn at once, then tuck the queen away.", "teal", true,
            "e2e4", "d7d5", "e4d5", "d8d5", "b1c3", "d5a5", "d2d4", "g8f6", "g1f3", "c7c6"),
        Opening("kings-indian", "King's Indian Defence", "As black: let white take the centre, castle, then strike at it.", "teal", true,
            "d2d4", "g8f6", "c2c4", "g7g6", "b1c3", "f8g7", "e2e4", "d7d6", "g1f3", "e8g8"),
    ];

    public static readonly IReadOnlyList<string> Sections = ["Basics", "Openings", "Defences"];

    // An opening: watch the line, play it with the next move shown, then play it from memory.
    private static Chapter Opening(string id, string title, string idea, string key, bool black, params string[] line)
    {
        var yours = Enumerable.Range(0, line.Length).Count(i => i % 2 == (black ? 1 : 0));
        return new Chapter(id, title, idea, "line", $"played the {title} from memory", key,
        [
            new(StepKind.See, "Watch", "Watch, then play it.", Position.StartFen, "line", MoveLimit: yours, Line: line, PlayBlack: black),
            new(StepKind.Use, "Play", "Follow the arrow.", Position.StartFen, "line", MoveLimit: yours, Line: line, PlayBlack: black),
            new(StepKind.Solo, "Alone", "From memory.", Position.StartFen, "line", MoveLimit: yours, Line: line, PlayBlack: black),
        ], black ? "Defences" : "Openings");
    }

    // The moves of a book line with the position after each; throws on a move that is not legal, so a wrong line fails at once.
    public static List<LineStep> LineSteps(string fen, IReadOnlyList<string> line)
    {
        var position = Position.FromFen(fen);
        var steps = new List<LineStep>();
        foreach (var uci in line)
        {
            var legal = position.LegalMoves();
            var found = legal.FindIndex(m => m.Uci == uci);
            if (found < 0)
            {
                throw new InvalidOperationException($"Book move {uci} is not legal in {position.ToFen()}");
            }

            var move = legal[found];

            var san = position.San(move);
            position.Make(move);
            steps.Add(new LineStep(uci, san, position.ToFen(), []));
        }

        return steps;
    }

    public static Chapter? Get(string id) => Chapters.FirstOrDefault(c => c.Id == id);

    // Whether this move solves the puzzle: the best kind of move, carrying the chapter's idea.
    public static bool Solves(Chapter chapter, MoveInfo move)
    {
        if (move.Grade is not ("best" or "good"))
        {
            return false;
        }

        var code = move.Insight?.Code;
        return chapter.Motif switch
        {
            "protects" => code == "protects" || (code is null or "free" && move.Grade == "best"),
            "mate" => code == "mate" && move.Grade == "best",
            _ => code == chapter.Motif,
        };
    }
}
