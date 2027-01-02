using Chess;

public partial class ChessApp
{
    private readonly ClientReactive<string?> _pickOpponent = new(null);
    private readonly ClientReactive<int?> _pickLevel = new(null);
    private readonly ClientReactive<string?> _pickColor = new(null);
    private readonly ClientReactive<string> _playMode = new("computer");

    // The board sits in the middle of the page at this width, with what belongs to it above and below.
    // Sized by the screen's height as well as its width, so the board and the controls under it fit without scrolling.
    // Below lg the stepper sits under the board; from lg it sits beside it (312 px with the gap), so the board takes the height.
    // A page with a board drops the page's width cap; the board column sets its own width.
    private const string GamePage = "max-w-none";

    private const string BoardColumn = "w-full max-w-[min(820px,calc(100dvh_-_440px))] lg:max-w-[calc(100dvh_-_250px_+_312px)] xl:max-w-[calc(100dvh_-_250px_+_624px)] mx-auto";

    // Rows above and below a centred board line up with the board, not with its side columns.
    private const string BesideBoard = "xl:px-[312px]";

    private static readonly string[] LevelNames = ["Gentle", "Easy", "Even", "Hard", "Sharp"];

    private void RenderPlay(UIView view)
    {
        _ = _rev.Value;
        if (_duelId.Value is { } duelId)
        {
            RenderDuel(view, duelId);
            return;
        }

        if (_freeGame.Value is { } game)
        {
            RenderGame(view, game, onLeave: async () =>
            {
                _freeGame.Value = null;
                _savedGame.Value = null;
                Bump();
            });
            return;
        }

        RenderSetup(view);
    }

    private void RenderSetup(UIView view)
    {
        var profile = _profile.Value;
        var opponentId = _pickOpponent.Value ?? profile.LastOpponent;
        var level = _pickLevel.Value ?? profile.LastLevel;
        var color = _pickColor.Value ?? profile.LastColor;

        // Centred around one big play button: what you play against, then how, then go.
        view.Column([Layout.Page, "items-center text-center gap-8"], content: view =>
        {
            view.ToggleGroupSingle([ToggleGroup.Root, PillGroup, "pt-2"], value: _playMode.Value, ariaLabel: "Play against",
                onValueChange: async v => { if (v is "computer" or "person") { _playMode.Value = v; } },
                content: group =>
                {
                    group.ToggleGroupItem([ToggleGroup.Item, Pill, "text-lg px-6 py-3"], value: "computer", content: v => v.Text(text: "vs Computer"));
                    group.ToggleGroupItem([ToggleGroup.Item, Pill, "text-lg px-6 py-3"], value: "person", content: v => v.Text(text: "vs Person"));
                });

            if (_playMode.Value == "person")
            {
                RenderDuelEntry(view);
                return;
            }

            view.Column(["default", "items-center gap-0"], content: view =>
            {
                view.Text([Text.Overline, "text-muted-foreground pb-2"], "Opponent");
                foreach (var o in Opponents.All)
                {
                    var on = o.Id == opponentId;
                    view.Box(
                        ["default", "py-1.5 px-4 cursor-pointer transition-opacity", on ? "opacity-100" : "opacity-35 hover:opacity-75"],
                        ariaLabel: o.Name,
                        onClick: async () => _pickOpponent.Value = o.Id,
                        content: view => view.Text(["text-3xl md:text-4xl font-black tracking-tight text-foreground"], o.Name));
                }
            });

            view.Row(["default", "justify-center gap-x-10 gap-y-5 flex-wrap"], content: view =>
            {
                view.Column(["default", "items-center gap-2"], content: view =>
                {
                    view.Text([Text.Overline, "text-muted-foreground"], "Strength");
                    view.ToggleGroupSingle([ToggleGroup.Root, PillGroup], value: level.ToString(), ariaLabel: "Strength",
                        onValueChange: async v => { if (int.TryParse(v, out var n)) { _pickLevel.Value = n; } },
                        content: group =>
                        {
                            for (var i = 1; i <= 5; i++)
                            {
                                var name = LevelNames[i - 1];
                                group.ToggleGroupItem([ToggleGroup.Item, Pill], value: i.ToString(), content: v => v.Text(text: name));
                            }
                        });
                });

                view.Column(["default", "items-center gap-2"], content: view =>
                {
                    view.Text([Text.Overline, "text-muted-foreground"], "You play");
                    view.ToggleGroupSingle([ToggleGroup.Root, PillGroup], value: color, ariaLabel: "Colour",
                        onValueChange: async v => { if (!string.IsNullOrEmpty(v)) { _pickColor.Value = v; } },
                        content: group =>
                        {
                            group.ToggleGroupItem([ToggleGroup.Item, Pill], value: "white", content: v => v.Text(text: "White"));
                            group.ToggleGroupItem([ToggleGroup.Item, Pill], value: "black", content: v => v.Text(text: "Black"));
                            group.ToggleGroupItem([ToggleGroup.Item, Pill], value: "random", content: v => v.Text(text: "Either"));
                        });
                });
            });

            var opponentName = Opponents.Get(opponentId).Name;
            view.Column(["default", "items-center gap-3 pt-2"], content: view =>
            {
                PlayButton(view, $"Start a game against {opponentName}", async () => await StartFreeGameAsync(opponentId, level, color));
                view.Text(["text-lg font-bold text-muted-foreground"], $"vs {opponentName}");
            });
        });
    }

    // The one big round button that starts something to play, on every page that has one.
    private static void PlayButton(UIView view, string ariaLabel, Func<Task> onClick) =>
        view.Button(
            ["w-28 h-28 rounded-full bg-foreground text-background flex items-center justify-center transition-transform hover:scale-105 active:scale-95"],
            ariaLabel: ariaLabel,
            onClick: onClick,
            content: v => v.Icon(["w-12 h-12 translate-x-1"], name: "play", filled: true));

    private void HelpPicker(UIView view, string help)
    {
        view.ToggleGroupSingle([ToggleGroup.Root, PillGroup], value: help, ariaLabel: "Help",
            onValueChange: async v =>
            {
                if (v is "full" or "light" or "off")
                {
                    _profile.Value = _profile.Value with { Help = v };
                }
            },
            content: group =>
            {
                group.ToggleGroupItem([ToggleGroup.Item, Pill], value: "full", content: v => v.Text(text: "Full"));
                group.ToggleGroupItem([ToggleGroup.Item, Pill], value: "light", content: v => v.Text(text: "Light"));
                group.ToggleGroupItem([ToggleGroup.Item, Pill], value: "off", content: v => v.Text(text: "Off"));
            });
    }

    // Every style setting in one place: the look, the two board effects and how much help the board gives.
    // The same panel is the Style menu during play and the settings on the You page.
    private void StyleControls(UIView view)
    {
        var profile = _profile.Value;
        view.Column(["default", "gap-5"], content: view =>
        {
            view.Column(["default", "gap-2"], content: view =>
            {
                view.Text([Text.Overline, "text-muted-foreground"], "Look");
                view.ToggleGroupSingle([ToggleGroup.Root, PillGroup], value: BoardTheme(profile.Theme), ariaLabel: "Look",
                    onValueChange: async v =>
                    {
                        if (v is "night" or "paper" or "terminal")
                        {
                            _profile.Value = _profile.Value with { Theme = v };
                            await ApplyThemeAsync(v);
                        }
                    },
                    content: group =>
                    {
                        group.ToggleGroupItem([ToggleGroup.Item, Pill], value: "night", content: v => v.Text(text: "Night"));
                        group.ToggleGroupItem([ToggleGroup.Item, Pill], value: "paper", content: v => v.Text(text: "Paper"));
                        group.ToggleGroupItem([ToggleGroup.Item, Pill], value: "terminal", content: v => v.Text(text: "Terminal"));
                    });
            });

            view.Column(["default", "gap-3"], content: view =>
            {
                view.Switch(value: profile.Lines, label: "Lines",
                    onValueChange: async on => _profile.Value = _profile.Value with { Lines = on });
                view.Switch(value: profile.Lights, label: "Glow",
                    onValueChange: async on => _profile.Value = _profile.Value with { Lights = on });
                view.Switch(value: profile.Preview, label: "Preview moves",
                    onValueChange: async on => _profile.Value = _profile.Value with { Preview = on });
            });

            view.Column(["default", "gap-2"], content: view =>
            {
                view.Text([Text.Overline, "text-muted-foreground"], "Help");
                HelpPicker(view, profile.Help);
            });
        });
    }

    private void StyleMenu(UIView view)
    {
        view.Popover(
            side: Side.Top,
            align: Align.Start,
            trigger: v => v.Button([Button.SecondaryMd, "rounded-full border-0"], text: "Style"),
            contentStyle: ["default", "w-80 p-5 bg-background text-foreground rounded-2xl"],
            content: StyleControls);
    }

    private void RenderGame(UIView view, Game game, Func<Task> onLeave)
    {
        var profile = _profile.Value;
        var interactive = !game.Over && game.PlayerToMove && !game.Thinking && game.Pack is not null;

        view.Column([Layout.Page, GamePage, "items-center gap-4"], content: view =>
        {
            view.Column(["default", BoardColumn, "gap-4"], content: view =>
            {
                view.Row(["default", BesideBoard, "items-end justify-between gap-x-6 gap-y-1 flex-wrap"], content: view =>
                {
                    view.Column(["default", "gap-0 min-w-0"], content: view =>
                    {
                        view.Text([Text.Overline, "text-muted-foreground"], LevelNames[game.Level - 1]);
                        view.Text(["text-3xl md:text-4xl font-black tracking-tight text-foreground"], game.Opponent.Name);
                    });

                    // The result takes the place of the status, so a finished game still fits on the screen.
                    if (game.Over)
                    {
                        RenderOutcome(view, game);
                    }
                    else
                    {
                        var yours = game.PlayerToMove && !game.Thinking;
                        var status = !yours ? "Their move"
                            : game.Pack is null ? "Your move"
                            : game.Position.InCheck() ? "Check. Your move" : "Your move";
                        view.Text(["text-2xl md:text-3xl font-black tracking-tight pb-0.5", yours ? "text-foreground" : "text-muted-foreground animate-pulse"], status);
                    }
                });

                view.ChessBoard(
                    game.Position.ToFen(),
                    game.Summary(),
                    whiteAtBottom: game.PlayerWhite,
                    interactive: interactive,
                    help: profile.Help,
                    theme: BoardTheme(profile.Theme),
                    lines: profile.Lines,
                    glow: profile.Lights,
                    packJson: game.PackJson,
                    lastMove: game.LastMoveUci,
                    // With the Preview moves switch on, a dropped move first shows what it causes, then plays itself.
                    tryFirst: profile.Preview,
                    centred: true,
                    onMove: async uci => await PlayerMoveAsync(game, uci),
                    onHelp: async _ => game.HelpUsed = true,
                    key: "free-board");

                // Settings and actions share one row, so the whole game fits on the screen.
                view.Row(["default", BesideBoard, "gap-2 flex-wrap items-center"], content: view =>
                {
                    StyleMenu(view);
                    view.Box(["flex-1"]);

                    if (!game.Over)
                    {
                        view.Button([Button.SecondaryMd, "rounded-full border-0"], text: "Resign",
                            disabled: game.Moves.Count == 0, disabledReason: "Make a move first",
                            onClick: async () => await FinishAsync(game, GameOutcome.Lost, "You resigned", false));
                        view.Button([Button.SecondaryMd, "rounded-full border-0"], text: "New opponent", onClick: onLeave);
                    }
                    else
                    {
                        view.Button([Button.PrimaryMd, "rounded-full px-6"], text: "Play again",
                            onClick: async () => await StartFreeGameAsync(game.Opponent.Id, game.Level, _profile.Value.LastColor));
                        view.Button([Button.SecondaryMd, "rounded-full border-0"], text: "New opponent", onClick: onLeave);
                    }
                });
            });
        });

        if (game.Over && game.Moments.Count > 0)
        {
            RenderRecap(view, game);
        }
    }

    private void RenderOutcome(UIView view, Game game)
    {
        view.Column(["default", "gap-0 items-end text-right min-w-0"], content: view =>
        {
            view.Text(["text-2xl md:text-3xl font-black tracking-tight", game.Outcome == GameOutcome.Won ? "text-brand-secondary" : ""], game.Headline ?? "Game over");
            if (game.Detail is { } detail)
            {
                view.Text(["text-sm text-muted-foreground"], detail);
            }
        });
    }

    private void RenderRecap(UIView view, Game game)
    {
        var profile = _profile.Value;
        view.Column([Layout.Page, "gap-8 pt-2"], content: view =>
        {
            view.Column(["default", "gap-1 pt-10"], content: view =>
            {
                view.Text(["text-4xl md:text-5xl font-black tracking-tighter"], "Three moments");
            });

            view.Column(["default", "gap-10 md:grid md:grid-cols-3 md:gap-8"], content: view =>
            {
                var index = 0;
                foreach (var moment in game.Moments.Take(3))
                {
                    var record = moment.Record;
                    var showBest = moment.Kind != "find";
                    var line = showBest ? record.BestLine : record.PlayedLine;
                    var insight = showBest ? record.Best : record.Played;
                    var uci = showBest ? record.BestUci : record.Uci;
                    var momentKey = $"moment-{index++}";
                    var whiteToMove = Position.FromFen(record.FenBefore).WhiteToMove;
                    view.Column(["default", "gap-3 min-w-0"], content: view =>
                    {
                        view.Text([Text.Overline, moment.Kind == "turning" ? "text-error" : "text-brand-secondary"], moment.Title);
                        view.ChessBoard(
                            record.FenBefore,
                            $"{moment.Title}: {moment.Text}",
                            whiteAtBottom: whiteToMove,
                            help: "full",
                            theme: BoardTheme(profile.Theme),
                            marks: [new Arrow(Sq.Name(Move.ParseUci(record.Uci).From), Sq.Name(Move.ParseUci(record.Uci).To), "idea")],
                            demo: new BoardDemo(uci, "best", line, insight?.Label, insight?.Why),
                            demoKey: momentKey,
                            key: momentKey);
                        view.Row([Layout.Row.Actions], content: view =>
                        {
                            view.Button([Button.SecondarySm, "rounded-full border-0"], text: "Challenge", onClick: async () => await ShareMomentAsync(record));
                        });
                    });
                }
            });
        });

        RenderShareDialog(view);
    }
}
