using Chess;

public partial class ChessApp
{
    private static Game NewGame(GameKind kind, Opponent opponent, int level, bool playerWhite, string help, string fen, string? chapterId = null, int stepIndex = 0)
    {
        var position = Position.FromFen(fen);
        var game = new Game
        {
            Kind = kind,
            Opponent = opponent,
            Level = level,
            PlayerWhite = playerWhite,
            Help = help,
            StartFen = fen,
            ChapterId = chapterId,
            StepIndex = stepIndex,
            Position = position,
            StartMaterial = Game.Material(position, playerWhite),
        };
        game.Keys.Add(position.Key());
        return game;
    }

    // Reads the position for the board. Done for the player's turn only, since the board shows the analysis only on the player's turn.
    private static async Task AnalyseAsync(Game game)
    {
        var fen = game.Position.ToFen();
        var pack = await Task.Run(() => Coach.Analyse(fen));
        game.Pack = pack;
        game.PackJson = ChessBoardExtensions.ToJson(pack);
        game.Likely.Clear();
    }

    private async Task StartFreeGameAsync(string opponentId, int level, string color)
    {
        var opponent = Opponents.Get(opponentId);
        var white = color switch
        {
            "black" => false,
            "random" => Random.Shared.Next(2) == 0,
            _ => true,
        };
        var game = NewGame(GameKind.Free, opponent, level, white, _profile.Value.Help, Position.StartFen);
        _profile.Value = _profile.Value with { LastOpponent = opponentId, LastLevel = level, LastColor = color };
        _freeGame.Value = game;
        SaveFreeGame(game);
        Bump();
        if (!game.PlayerToMove)
        {
            await OpponentMoveAsync(game);
        }
        else
        {
            await AnalyseAsync(game);
            Bump();
        }
    }

    private async Task PlayerMoveAsync(Game game, string uci)
    {
        if (game.Over || !game.PlayerToMove || game.Thinking)
        {
            return;
        }

        var info = game.Pack?.Moves.FirstOrDefault(m => m.Uci == uci);
        if (info is null || game.Pack!.Fen != game.Position.ToFen())
        {
            // The board sent a move for a position the server has moved past; the fresh analysis is on its way.
            return;
        }

        var move = Move.ParseUci(uci);
        var best = game.Pack.Moves[0];
        var fenBefore = game.Position.ToFen();

        if (game.Kind == GameKind.Puzzle)
        {
            await PuzzleAttemptAsync(game, info);
            return;
        }

        if (game.Kind == GameKind.Line)
        {
            await LineMoveAsync(game, info);
            return;
        }

        game.Records.Add(new MoveRecord(game.Moves.Count, fenBefore, uci, info.San, info.Grade, info.Score,
            best.Uci, best.San, best.Score, info.Insight, best.Insight, best.Line, info.Line));
        RecordHabit(info);

        Apply(game, move, info.San, byPlayer: true);
        SaveFreeGame(game);
        if (await CheckEndAsync(game, info))
        {
            return;
        }

        await OpponentMoveAsync(game);
    }

    private void SaveFreeGame(Game game)
    {
        if (game.Kind != GameKind.Free || !ReferenceEquals(game, _freeGame.Value))
        {
            return;
        }

        _savedGame.Value = game.Over ? null : new SavedGame(game.Opponent.Id, game.Level, game.PlayerWhite, game.StartFen, game.Moves.Select(m => m.Uci).ToList());
    }

    // Brings back the game that was on before a restart, by playing its moves again from the start.
    private async Task RestoreFreeGameAsync()
    {
        if (_freeGame.Value is not null)
        {
            return;
        }

        await _savedGame.LoadForAsync(Me);
        if (_savedGame.Value is not { } saved)
        {
            return;
        }

        var game = NewGame(GameKind.Free, Opponents.Get(saved.OpponentId), saved.Level, saved.PlayerWhite, _profile.Value.Help, saved.StartFen);
        foreach (var uci in saved.Moves)
        {
            var move = Move.ParseUci(uci);
            if (!game.Position.LegalMoves().Contains(move))
            {
                // A saved game that no longer replays is dropped rather than shown wrong.
                _savedGame.Value = null;
                return;
            }

            var byPlayer = game.Position.WhiteToMove == game.PlayerWhite;
            Apply(game, move, game.Position.San(move), byPlayer);
        }

        _freeGame.Value = game;
        Bump();
        if (game.PlayerToMove)
        {
            await AnalyseAsync(game);
            Bump();
        }
        else
        {
            await OpponentMoveAsync(game);
        }
    }

    private static void Apply(Game game, Move move, string san, bool byPlayer)
    {
        var fenBefore = game.Position.ToFen();
        game.Position.Make(move);
        game.Moves.Add(new PlayedMove(move.Uci, san, byPlayer, fenBefore));
        game.Keys.Add(game.Position.Key());
        game.Pack = null;
        game.PackJson = null;
    }

    private async Task OpponentMoveAsync(Game game)
    {
        game.Thinking = true;
        Bump();
        try
        {
            var pace = Task.Delay(game.Opponent.PaceMs);
            var fen = game.Position.ToFen();
            var mirror = _profile.Value.Mistakes;
            var move = await Task.Run(() => Opponents.Choose(game.Opponent, game.Level, Position.FromFen(fen), Random.Shared, mirror));
            await pace;

            // The player resigned while it was thinking: the game is already over and counted
            if (game.Over)
            {
                return;
            }

            Apply(game, move, game.Position.San(move), byPlayer: false);
            SaveFreeGame(game);
            if (await CheckEndAsync(game, null))
            {
                return;
            }

            await AnalyseAsync(game);
        }
        finally
        {
            game.Thinking = false;
            Bump();
        }
    }

    // Ends the game when the rules or the lesson's goal say so. Returns whether it ended.
    private async Task<bool> CheckEndAsync(Game game, MoveInfo? playerMove)
    {
        var status = game.Position.Status(game.Keys);
        if (status != GameStatus.Playing)
        {
            var playerMated = status == GameStatus.Checkmate && game.PlayerToMove;
            var outcome = status == GameStatus.Checkmate ? (playerMated ? GameOutcome.Lost : GameOutcome.Won) : GameOutcome.Drawn;
            var headline = status switch
            {
                GameStatus.Checkmate => playerMated ? "Checkmated" : "Checkmate. You win",
                GameStatus.Stalemate => "Stalemate",
                GameStatus.Repetition => "Draw by repetition",
                GameStatus.FiftyMoves => "Draw by the fifty-move rule",
                _ => "Draw. Not enough material",
            };
            await FinishAsync(game, outcome, headline, outcome == GameOutcome.Won && game.Kind == GameKind.Goal);
            return true;
        }

        if (game.Kind != GameKind.Goal || Campaign.Get(game.ChapterId ?? "") is not { } chapter)
        {
            return false;
        }

        var step = chapter.Steps[game.StepIndex];
        var gained = game.MaterialNow - game.StartMaterial;
        switch (step.Goal)
        {
            case "keep" when gained <= -3:
                await FinishAsync(game, GameOutcome.Lost, "You lost a piece", false,
                    "Tap Danger before each move: it shows what they are aiming at.");
                return true;
            case "keep" when game.PlayerMoveCount >= step.MoveLimit && !game.PlayerToMove:
                await FinishAsync(game, GameOutcome.Won, "Nothing lost", true);
                return true;
            case "motif" when playerMove?.Insight?.Code == chapter.Motif || gained >= 3:
                await FinishAsync(game, GameOutcome.Won, $"{chapter.Title}, used", true);
                return true;
            case "motif" or "mate" when game.PlayerMoveCount >= step.MoveLimit && !game.PlayerToMove:
                await FinishAsync(game, GameOutcome.Lost, "Out of moves", false,
                    step.Goal == "mate" ? "Box the king in with the rook, then bring the queen close." : "Look for a piece that attacks two things at once.");
                return true;
        }

        return false;
    }

    private async Task FinishAsync(Game game, GameOutcome outcome, string headline, bool completesStep, string? detail = null)
    {
        game.Outcome = outcome;
        game.Headline = headline;
        game.Detail = detail;
        game.Moments = Recap.Build(game);
        if (game.Kind == GameKind.Free)
        {
            _profile.Value = _profile.Value with
            {
                Games = _profile.Value.Games + 1,
                Wins = _profile.Value.Wins + (outcome == GameOutcome.Won ? 1 : 0),
            };
        }

        if (completesStep)
        {
            CompleteStep(game, unaided: false);
        }

        SaveFreeGame(game);

        Bump();
        await Task.CompletedTask;
    }

    private async Task PuzzleAttemptAsync(Game game, MoveInfo info)
    {
        var chapter = game.ChapterId is { } id ? Campaign.Get(id) : null;
        game.Attempts++;
        var solved = chapter is not null ? Campaign.Solves(chapter, info) : info.Grade is "best" or "good";
        // The line the move starts is shown either way: a solved puzzle shows its idea, a miss shows what goes wrong.
        game.Demo = new BoardDemo(info.Uci, "best", info.Line, info.Insight?.Label, info.Insight?.Why, Seen: true);
        game.DemoRun++;
        if (solved)
        {
            game.Outcome = GameOutcome.Solved;
            game.Headline = game.Attempts == 1 ? "Found it" : $"Found it on try {game.Attempts}";
            game.Detail = info.Insight?.Why;
            if (chapter is not null)
            {
                CompleteStep(game, unaided: game.Attempts == 1 && !game.HelpUsed);
            }
        }
        else
        {
            game.Headline = info.Grade is "best" or "good" ? "Good move, different idea" : "Not this one";
            game.Detail = info.Insight?.Why ?? "Watch the reply, then try again.";
        }

        Bump();
        await Task.CompletedTask;
    }

    // The book line of a lesson game, or null for any other game.
    private static IReadOnlyList<string>? BookLine(Game game) =>
        game.Kind == GameKind.Line && game.ChapterId is { } id && Campaign.Get(id) is { } chapter ? chapter.Steps[game.StepIndex].Line : null;

    // The book move the person should play next, or null when the line is done.
    private static string? NextBookMove(Game game) =>
        BookLine(game) is { } line && game.Moves.Count < line.Count ? line[game.Moves.Count] : null;

    private void PlayBookMove(Game game, string uci)
    {
        var step = Campaign.LineSteps(game.Position.ToFen(), [uci])[0];
        Apply(game, game.Position.LegalMoves().First(m => m.Uci == uci), step.San, byPlayer: false);
    }

    private async Task LineMoveAsync(Game game, MoveInfo info)
    {
        if (BookLine(game) is not { } line || NextBookMove(game) is not { } expected)
        {
            return;
        }

        if (info.Uci != expected)
        {
            // The book move is shown on the board, so the next try knows what to play.
            var book = Campaign.LineSteps(game.Position.ToFen(), [expected])[0];
            game.Headline = "Not yet";
            game.Detail = "This is the book move.";
            game.Demo = new BoardDemo(book.Uci, "best", [book], "Book move", null, Seen: true, Good: true);
            game.DemoRun++;
            Bump();
            return;
        }

        Apply(game, Move.ParseUci(info.Uci), info.San, byPlayer: true);
        if (game.Moves.Count < line.Count)
        {
            game.Thinking = true;
            Bump();
            await Task.Delay(600);
            PlayBookMove(game, line[game.Moves.Count]);
            game.Thinking = false;
        }

        if (game.Moves.Count >= line.Count)
        {
            game.Outcome = GameOutcome.Solved;
            game.Headline = "Solved";
            CompleteStep(game, unaided: game.Help == "off" && !game.HelpUsed);
            Bump();
            return;
        }

        await AnalyseAsync(game);
        Bump();
    }

    private void RetryPuzzle(Game game)
    {
        game.Demo = null;
        game.Headline = null;
        game.Detail = null;
        Bump();
    }

    private void CompleteStep(Game game, bool unaided)
    {
        if (game.ChapterId is not { } id || Campaign.Get(id) is not { } chapter)
        {
            return;
        }

        var profile = _profile.Value;
        var done = profile.ChapterSteps.GetValueOrDefault(id);
        var steps = new Dictionary<string, int>(profile.ChapterSteps) { [id] = Math.Max(done, game.StepIndex + 1) };
        var abilities = profile.Abilities;
        if (chapter.Steps[game.StepIndex].Kind == StepKind.Solo && unaided && abilities.All(a => a.Chapter != id))
        {
            abilities = [.. abilities, new Ability(id, $"You {chapter.Skill}.", DateTime.UtcNow)];
        }

        _profile.Value = profile with { ChapterSteps = steps, Abilities = abilities };
    }

    // Counts the player's habits, which the Mirror plays back at them.
    private void RecordHabit(MoveInfo info)
    {
        var m = _profile.Value.Mistakes;
        var code = info.Insight?.Code;
        _profile.Value = _profile.Value with
        {
            Mistakes = m with
            {
                Moves = m.Moves + 1,
                Blunders = m.Blunders + (info.Grade == "blunder" ? 1 : 0),
                Risky = m.Risky + (info.Grade == "risky" ? 1 : 0),
                MissedThreats = m.MissedThreats + (code == "ignores" ? 1 : 0),
                Hung = m.Hung + (code == "hangs" ? 1 : 0),
            },
        };
    }
}
