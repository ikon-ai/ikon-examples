using Chess;

public sealed record ChallengeRow(
    string Id,
    string Fen,
    string Played,
    string PlayedSan,
    string Best,
    string BestSan,
    string Label,
    string Why,
    string? AuthorId,
    string? AuthorName,
    int Attempts,
    int Solved);

public sealed class ChallengeState
{
    public required ChallengeRow Row { get; init; }
    public required Game Game { get; init; }
    public bool Revealed { get; set; }
}

public partial class ChessApp
{
    private async Task CreateTablesAsync()
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await connection.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS challenges (
                id text PRIMARY KEY,
                fen text NOT NULL,
                played text NOT NULL,
                played_san text NOT NULL,
                best text NOT NULL,
                best_san text NOT NULL,
                label text NOT NULL,
                why text NOT NULL,
                created_at timestamptz NOT NULL DEFAULT now(),
                attempts integer NOT NULL DEFAULT 0,
                solved integer NOT NULL DEFAULT 0)
            """);
        await connection.ExecuteAsync("ALTER TABLE challenges ADD COLUMN IF NOT EXISTS author_id text");
    }

    // "Find the better move": the position before the player's move, with the stronger move hidden.
    private async Task ShareMomentAsync(MoveRecord record)
    {
        _sharing.Value = true;
        _shareLink.Value = null;
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
        var label = record.Best?.Label ?? "A stronger move";
        var why = record.Best?.Why ?? "There was a move that kept more material.";
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO challenges (id, fen, played, played_san, best, best_san, label, why, author_id)
            VALUES (@id, @fen, @played, @playedSan, @best, @bestSan, @label, @why, @authorId)
            """,
            new { id, fen = record.FenBefore, played = record.Uci, playedSan = record.San, best = record.BestUci, bestSan = record.BestSan, label, why, authorId = app.SessionIdentity.UserId });
        _shareLink.Value = app.JoinUrl(new { challenge = id });
    }

    private void RenderShareDialog(UIView view)
    {
        view.Dialog(
            open: _sharing.Value,
            onOpenChange: async open => _sharing.Value = open,
            title: "Can they spot it?",
            description: "Your friend gets the position before your move. They see what you played only after they try.",
            content: view =>
            {
                if (_shareLink.Value is { } link)
                {
                    view.CopyField(link, label: "Challenge link");
                }
                else
                {
                    view.Text([Text.Body, "text-muted-foreground"], "Making the link");
                }
            });
    }

    private async Task OpenChallengeAsync(string id)
    {
        ChallengeRow? row;
        await using (var connection = await app.DatabaseAsync())
        {
            await connection.OpenAsync();
            row = await connection.QuerySingleOrDefaultAsync<ChallengeRow>("""
                UPDATE challenges c SET used_at = now() WHERE c.id = @id
                RETURNING c.id, c.fen, c.played, c.played_san AS PlayedSan, c.best, c.best_san AS BestSan, c.label, c.why, c.author_id AS AuthorId,
                    (SELECT p.name FROM players p WHERE p.user_id = c.author_id) AS AuthorName, c.attempts, c.solved
                """, new { id });
        }

        if (row is null)
        {
            Fail("Couldn't find this challenge. It may have been deleted, or the link was not copied whole.");
            return;
        }

        var white = Position.FromFen(row.Fen).WhiteToMove;
        var game = NewGame(GameKind.Puzzle, Opponents.Get("architect"), 3, white, "off", row.Fen);
        await AnalyseAsync(game);
        _challenge.Value = new ChallengeState { Row = row, Game = game };
        Bump();
    }

    private async Task ChallengeMoveAsync(ChallengeState state, string uci)
    {
        var game = state.Game;
        if (state.Revealed || game.Pack?.Moves.FirstOrDefault(m => m.Uci == uci) is not { } info)
        {
            return;
        }

        var solved = info.Grade is "best" or "good" && uci != state.Row.Played;
        game.Attempts++;
        game.Outcome = solved ? GameOutcome.Solved : GameOutcome.Missed;
        game.Headline = solved ? "You saw it" : uci == state.Row.Played ? "Same as them" : "Not quite";
        game.Detail = solved ? info.Insight?.Why : info.Insight?.Why ?? "There was a stronger move.";
        state.Revealed = true;
        var best = game.Pack.Moves.FirstOrDefault(m => m.Uci == state.Row.Best) ?? game.Pack.Moves[0];
        game.Demo = new BoardDemo(best.Uci, "best", best.Line, state.Row.Label, state.Row.Why);
        game.DemoRun++;
        Bump();

        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await connection.ExecuteAsync(
            "UPDATE challenges SET attempts = attempts + 1, solved = solved + @add, used_at = now() WHERE id = @id",
            new { id = state.Row.Id, add = solved ? 1 : 0 });
    }

    private void RenderChallenge(UIView view, ChallengeState state)
    {
        _ = _rev.Value;
        var game = state.Game;
        var row = state.Row;
        view.Column([Layout.Page, GamePage, "items-center gap-4"], content: view =>
        {
            view.Column(["default", BoardColumn, "gap-4"], content: view =>
            {
                view.Row(["default", BesideBoard, "items-end justify-between gap-x-6 gap-y-1 flex-wrap"], content: view =>
                {
                    view.Column(["default", "gap-0"], content: view =>
                    {
                        view.Text([Text.Overline], row.AuthorId is { } authorId ? $"From {Names.Shown(authorId, row.AuthorName)}" : "From a friend");
                        view.Text(["text-3xl md:text-4xl font-black tracking-tighter leading-none text-foreground"], "Find the better move");
                    });

                    if (state.Revealed)
                    {
                        view.Text(["text-2xl md:text-3xl font-black tracking-tight", game.Outcome == GameOutcome.Solved ? "text-brand-secondary" : ""], game.Headline ?? "");
                    }
                });

                view.ChessBoard(
                    game.Position.ToFen(),
                    game.Summary(),
                    whiteAtBottom: game.PlayerWhite,
                    interactive: !state.Revealed && game.Pack is not null,
                    help: state.Revealed ? "full" : "off",
                    theme: BoardTheme(_profile.Value.Theme),
                    packJson: game.PackJson,
                    marks: state.Revealed ? [new Arrow(row.Played[..2], row.Played[2..4], "danger")] : null,
                    demo: game.Demo,
                    demoKey: $"challenge-{row.Id}-{game.DemoRun}",
                    centred: true,
                    onMove: async uci => await ChallengeMoveAsync(state, uci),
                    key: $"challenge-{row.Id}");

                view.Row([Layout.Row.Actions, BesideBoard], content: view =>
                {
                    view.Button([state.Revealed ? Button.PrimaryLg : Button.SecondaryMd, "rounded-full border-0"], text: state.Revealed ? "Play a game" : "Close",
                        path: "/play", onClick: async () => { _challenge.Value = null; Bump(); });
                });
            });
        });
    }
}
