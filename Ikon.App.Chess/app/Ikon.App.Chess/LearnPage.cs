using Chess;

public partial class ChessApp
{
    private void RenderLearn(UIView view, string path)
    {
        _ = _rev.Value;
        var chapterId = path.StartsWith("/learn/") ? path["/learn/".Length..] : null;
        if (chapterId is not null && Campaign.Get(chapterId) is { } chapter)
        {
            RenderChapter(view, chapter);
            return;
        }

        RenderChapterList(view);
    }

    private void RenderChapterList(UIView view)
    {
        var profile = _profile.Value;
        view.Column([Layout.Page, "gap-10"], content: view =>
        {
            foreach (var section in Campaign.Sections)
            {
                view.Column(["default", "gap-2"], content: view =>
                {
                    view.Text([Text.Overline, "text-muted-foreground px-5 md:px-6"], section);
                    var number = 1;
                    foreach (var chapter in Campaign.Chapters.Where(c => c.Section == section))
                    {
                        var done = profile.ChapterSteps.GetValueOrDefault(chapter.Id);
                        var learned = profile.Abilities.Any(a => a.Chapter == chapter.Id);
                        var state = learned ? "Learned" : done >= chapter.Steps.Count ? "Done" : done > 0 ? $"{done} of {chapter.Steps.Count}" : "New";
                        var n = number++;
                        view.Box(
                            ["default", "flex items-baseline gap-4 md:gap-8 px-5 md:px-6 py-4 cursor-pointer rounded-2xl transition-colors hover:bg-foreground/5"],
                            path: $"/learn/{chapter.Id}",
                            ariaLabel: $"{chapter.Title}, {state}",
                            content: view =>
                            {
                                view.Text(["text-5xl md:text-6xl font-black tabular-nums w-14 md:w-20 shrink-0 text-muted-foreground"], n.ToString());
                                view.Text(["text-2xl md:text-3xl font-extrabold tracking-tight flex-1 min-w-0"], chapter.Title);
                                view.Text([Text.Label, learned ? "text-foreground" : "text-muted-foreground", "shrink-0 pr-2"], state);
                            });
                    }
                });
            }
        });
    }

    private void RenderChapter(UIView view, Chapter chapter)
    {
        var profile = _profile.Value;
        var done = profile.ChapterSteps.GetValueOrDefault(chapter.Id);
        var game = _lessonGame.Value is { } g && g.ChapterId == chapter.Id ? g : null;
        var current = game?.StepIndex ?? Math.Min(done, chapter.Steps.Count - 1);
        var step = chapter.Steps[current];

        view.Column([Layout.Page, GamePage, "items-center gap-3 pt-0"], content: view =>
        {
            // One row: where you are and the four steps, so the board gets the rest of the screen.
            view.Row(["default", BoardColumn, BesideBoard, "items-center justify-between gap-x-4 gap-y-2 flex-wrap"], content: view =>
            {
                view.Row(["default", "items-center gap-3 min-w-0"], content: view =>
                {
                    view.Button([Button.SecondarySm, "rounded-full border-0"], text: "Ideas", path: "/learn");
                    view.Text(["text-2xl md:text-3xl font-black tracking-tight text-foreground"], chapter.Title);
                });

                view.Row(["default", "gap-1 flex-wrap"], content: view =>
                {
                    for (var i = 0; i < chapter.Steps.Count; i++)
                    {
                        var s = chapter.Steps[i];
                        var index = i;
                        var open = i <= done;
                        var on = i == current;
                        var label = $"{i + 1} {s.Title}";
                        view.Button(
                            [on ? Button.PrimarySm : Button.SecondarySm, "rounded-full border-0", i < done || on ? "" : "opacity-50"],
                            text: label,
                            ariaLabel: i < done ? $"{label}, done" : label,
                            disabled: !open,
                            disabledReason: "Finish the step before it",
                            onClick: async () => await StartStepAsync(chapter, index));
                    }

                    StyleMenu(view);
                });
            });

            if (game is null)
            {
                view.Column(["default", BoardColumn, "items-center text-center gap-6 pt-16"], content: view =>
                {
                    view.Text(["text-3xl md:text-4xl font-black tracking-tight text-foreground"], step.Prompt);
                    PlayButton(view, done >= chapter.Steps.Count ? $"Go again: {step.Title}" : $"Start: {step.Title}",
                        async () => await StartStepAsync(chapter, current));
                    view.Text(["text-lg font-bold text-muted-foreground"], $"{current + 1} {step.Title}");
                });
                return;
            }

            RenderStep(view, chapter, step, game);
        });
    }

    private void RenderStep(UIView view, Chapter chapter, CampaignStep step, Game game)
    {
        var profile = _profile.Value;
        var interactive = !game.Over && game.PlayerToMove && !game.Thinking && game.Pack is not null && game.Headline is null;
        var isPuzzle = game.Kind == GameKind.Puzzle;
        var solved = game.Outcome is GameOutcome.Solved or GameOutcome.Won;
        var failed = !solved && game.Headline is not null;

        view.Column(["default", BoardColumn, "gap-3"], content: view =>
        {
            // The result: one solid band that says plainly whether it worked, with the one thing to do next.
            if (solved || failed)
            {
                view.Box(["default", BesideBoard], content: view => view.Row([solved ? "bg-emerald-600" : "bg-rose-600", "h-16 shrink-0 rounded-2xl px-5 items-center justify-between gap-4 flex-nowrap"], content: view =>
                {
                    var earned = solved && step.Kind == StepKind.Solo && game.Attempts == 1
                        ? _profile.Value.Abilities.FirstOrDefault(a => a.Chapter == chapter.Id)?.Text
                        : null;
                    view.Column(["default", "gap-0 min-w-0"], content: view =>
                    {
                        view.Text(["text-2xl font-black text-white"], solved ? "Solved" : game.Over ? "Not this time" : "Not yet");
                        if (earned is not null)
                        {
                            view.Text(["text-sm font-semibold text-white/90"], earned);
                        }
                    });

                    if (solved)
                    {
                        if (game.StepIndex + 1 < chapter.Steps.Count)
                        {
                            view.Button([Button.SecondaryMd, "rounded-full border-0 bg-white text-black hover:bg-white/90"], text: $"Continue: {chapter.Steps[game.StepIndex + 1].Title}",
                                onClick: async () => await StartStepAsync(chapter, game.StepIndex + 1));
                        }
                        else if (Campaign.Chapters.SkipWhile(c => c.Id != chapter.Id).Skip(1).FirstOrDefault() is { } next)
                        {
                            view.Button([Button.SecondaryMd, "rounded-full border-0 bg-white text-black hover:bg-white/90"], text: $"Continue: {next.Title}", path: $"/learn/{next.Id}",
                                onClick: async () => { _lessonGame.Value = null; Bump(); });
                        }
                        else
                        {
                            view.Button([Button.SecondaryMd, "rounded-full border-0 bg-white text-black hover:bg-white/90"], text: "Play a game", path: "/play");
                        }
                    }
                    else
                    {
                        view.Button([Button.SecondaryMd, "rounded-full border-0 bg-white text-black hover:bg-white/90"], text: "Try again",
                            onClick: async () =>
                            {
                                if (isPuzzle && !game.Over)
                                {
                                    RetryPuzzle(game);
                                }
                                else
                                {
                                    await StartStepAsync(chapter, game.StepIndex);
                                }
                            });
                    }
                }));
            }
            else
            {
                // The same height as the result band that takes its place, so the board never moves.
                view.Row(["default", BesideBoard, "h-16 shrink-0 items-center justify-between gap-x-6 flex-nowrap"], content: view =>
                {
                    view.Text(["text-xl md:text-2xl font-extrabold tracking-tight text-foreground truncate min-w-0"], step.Prompt);
                    if (!isPuzzle && !game.Over)
                    {
                        var left = Math.Max(0, step.MoveLimit - game.PlayerMoveCount);
                        view.Text(["text-lg font-bold tabular-nums text-muted-foreground whitespace-nowrap shrink-0"], game.Thinking ? "Thinking" : $"{left} moves left");
                    }
                });
            }

            view.ChessBoard(
                game.Position.ToFen(),
                game.Summary(),
                whiteAtBottom: game.PlayerWhite,
                interactive: interactive,
                help: game.Help,
                theme: BoardTheme(profile.Theme),
                lines: profile.Lines,
                glow: profile.Lights,
                packJson: game.PackJson,
                lastMove: game.LastMoveUci,
                marks: step.Kind == StepKind.Use && !game.Over && game.Headline is null && NextBookMove(game) is { } next
                    ? [new Arrow(next[..2], next[2..4], "idea")]
                    : null,
                demo: game.Demo,
                demoKey: $"{chapter.Id}-{game.StepIndex}-{game.DemoRun}",
                // Puzzles and book lines answer at once; a lesson game shows a move's effect first, as Play does.
                tryFirst: game.Kind == GameKind.Goal && profile.Preview,
                centred: true,
                onMove: async uci => await PlayerMoveAsync(game, uci),
                onHelp: async _ => game.HelpUsed = true,
                key: $"lesson-{chapter.Id}-{game.StepIndex}");

        });
    }

    private static string HelpWord(string help) => help switch
    {
        "full" => "full",
        "light" => "light",
        _ => "off",
    };

    private async Task StartStepAsync(Chapter chapter, int index)
    {
        var step = chapter.Steps[index];
        var help = step.Kind switch
        {
            StepKind.See or StepKind.Use => "full",
            StepKind.Spot => "light",
            _ => "off",
        };
        var kind = step.Goal switch { "puzzle" => GameKind.Puzzle, "line" => GameKind.Line, _ => GameKind.Goal };
        var white = step.Goal == "line" ? !step.PlayBlack : Position.FromFen(step.Fen).WhiteToMove;
        var game = NewGame(kind, Opponents.Get(step.Opponent), level: 2, playerWhite: white, help, step.Fen, chapter.Id, index);
        if (step.PlayBlack && step.Line is { Count: > 0 } book)
        {
            PlayBookMove(game, book[0]);
        }

        _lessonGame.Value = game;
        Bump();
        await AnalyseAsync(game);

        if (step.Kind == StepKind.See && step.Line is { Count: > 0 } watch)
        {
            // The whole line plays out from the start; then the person plays it.
            var steps = Campaign.LineSteps(step.Fen, watch);
            game.Demo = new BoardDemo(steps[0].Uci, "best", steps, chapter.Title, chapter.Idea, Good: true);
            game.DemoRun++;
            Bump();
            return;
        }

        if (step.Kind == StepKind.See && game.Pack?.Moves.FirstOrDefault(m => Campaign.Solves(chapter, m)) is { } solution)
        {
            game.Demo = new BoardDemo(solution.Uci, "best", solution.Line, solution.Insight?.Label, solution.Insight?.Why);
            game.DemoRun++;
        }

        Bump();
    }
}
