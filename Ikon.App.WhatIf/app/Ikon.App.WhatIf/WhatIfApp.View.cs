public partial class WhatIfApp
{
    private const string Round = "rounded-full";
    private const string IconOnly = "size-11 shrink-0 rounded-full p-0";
    private const string Clear = "border-0 bg-card/60 hover:bg-card";

    private void Render(UIView view) => view.Column(["h-dvh w-full overflow-hidden bg-background text-foreground"], content: page =>
    {
        Header(page);

        if (_offer.Value is { } offer)
        {
            Unfit(page, offer);
            return;
        }

        page.Row(["min-h-0 w-full flex-1"], key: "middle", content: middle =>
        {
            middle.Column(["h-full min-w-0 flex-1"], key: "left", content: left =>
            {
                Picture(left);
                Dock(left);
            });

            if (_isLooking.Value)
            {
                Cards(middle);
            }
        });
        Dialogs(page);
    });

    private void Dialogs(UIView page)
    {
        InviteDialog(page);
        CompareDialog(page);
        DeleteDialogs(page);
    }

    /// <summary>Instead of a place and a number that would mean nothing.</summary>
    private void Unfit(UIView view, Offer offer)
    {
        view.Column(["min-h-0 w-full flex-1 items-center justify-center gap-8 overflow-y-auto px-6 text-center"], key: "unfit", content: page =>
        {
            page.Column(["max-w-2xl items-center gap-3"], props: new Dictionary<string, object> { ["role"] = "status" }, content: text =>
            {
                text.Heading(["font-heading text-2xl font-semibold leading-tight text-balance md:text-4xl"], text: offer.Why, level: 1);

                if (offer.Nearest != null)
                {
                    text.Text(["text-lg leading-snug text-pretty md:text-xl"], offer.Text);
                }
            });
            page.Row(["flex-wrap justify-center gap-2"], key: "decide", content: decide =>
            {
                if (offer.Nearest != null)
                {
                    decide.Button([Button.PrimaryMd, Round, "h-12 px-6"], "Run that", onClick: () => TakeOfferAsync(offer));
                }

                decide.Button([Button.SecondaryMd, Round, "h-12 px-6", Clear], $"Back to {Board.Business.Name}", onClick: async () => _offer.Value = null);
            });
        });
        view.Column(["w-full shrink-0 items-center gap-3 px-3 pb-3 md:px-6 md:pb-5"], key: "dock", content: Field);
        Dialogs(view);
    }

    private void Header(UIView view)
    {
        var history = _history.Value;
        view.Row(["w-full shrink-0 items-center gap-1 px-3 pt-2 md:gap-2 md:px-5 md:pt-3"], key: "header", content: row =>
        {
            row.Image(["size-9 md:size-10"], src: "/favicon-192.png", alt: "What If");
            BusinessMenu(row, history.Now.Business);
            row.Row(["ml-auto shrink-0 items-center gap-0.5 md:gap-2"], key: "actions", content: actions =>
            {
                actions.Button([Button.GhostMd, IconOnly], icon: "undo-2", ariaLabel: "Undo", tooltip: history.CanUndo is { } undo ? $"Undo: {undo}" : "Undo", disabled: history.CanUndo == null, disabledReason: "Nothing to undo", onClick: () => GoAsync(h => h.Undo()));
                actions.Button([Button.GhostMd, IconOnly], icon: "redo-2", ariaLabel: "Redo", tooltip: history.CanRedo is { } redo ? $"Redo: {redo}" : "Redo", disabled: history.CanRedo == null, disabledReason: "Nothing to redo", onClick: () => GoAsync(h => h.Redo()));
                actions.Button([Button.SecondaryMd, Round, "border-0 bg-card max-md:size-11 max-md:p-0"], icon: "send", ariaLabel: "Share", onClick: async () => _isInviting.Value = true, content: Wide("Share", "send"));
                MoreMenu(actions);
            });
        });

        if (_problem.Value is { } problem)
        {
            view.Box(["absolute inset-x-0 bottom-28 z-20 mx-auto w-full max-w-xl px-4"], key: "problem", content: box => box.Alert(problem, tone: SemanticTone.Neutral, onDismiss: async () => _problem.Value = null));
        }
    }

    /// <summary>A button with its words on a wide page, and only its icon on a phone.</summary>
    private static Action<UIView> Wide(string text, string icon) => view =>
    {
        view.Icon(["size-5"], name: icon);
        view.Text(["hidden pl-2 md:inline"], text);
    };

    /// <summary>The business on the page. Under its name are the person's others and the examples.</summary>
    private void BusinessMenu(UIView view, Business business)
    {
        view.DropdownMenu(key: "businesses", open: _menu.Value == "businesses", onOpenChange: async open => _menu.Value = open ? "businesses" : null, align: Align.Start, trigger: t => t.Button([Button.GhostMd, "h-11 min-w-0 gap-1 rounded-full px-2 font-heading text-lg font-semibold md:text-xl"], ariaLabel: $"{business.Name}, other businesses", content: b =>
        {
            b.Text(["min-w-0 truncate"], business.Name);
            b.Icon(["size-5 shrink-0"], name: "chevron-down");
        }), contentStyle: ["default", "max-h-[70dvh] w-80 max-w-[calc(100vw-1.5rem)] overflow-y-auto"], content: menu =>
        {
            var others = _mine.Value.All.Where(m => m.Room != Room && Today.DayNumber - m.Day <= Cabinet.Lifetime.Days).ToList();

            foreach (var mine in others)
            {
                menu.Link(["flex min-h-11 items-center gap-3 rounded-lg px-3 py-2 font-semibold text-foreground no-underline hover:bg-muted"], key: mine.Room, text: mine.Name, href: app.JoinUrl(new { room = mine.Room }), rel: "external");
            }

            if (others.Count > 0)
            {
                menu.Box([Menu.Separator]);
            }

            foreach (var (words, example) in Examples.All)
            {
                menu.Button([Menu.Item, "h-auto min-h-11 w-full whitespace-normal text-left"], key: example.Name, onClick: Choose(() => OpenExampleAsync(example)), content: item => item.Column(["gap-0.5"], content: text =>
                {
                    text.Text(["font-semibold"], example.Name);
                    text.Text(["text-sm text-muted-foreground"], words);
                }));
            }
        });
    }

    private void MoreMenu(UIView view) => view.DropdownMenu(key: "more", open: _menu.Value == "more", onOpenChange: async open => _menu.Value = open ? "more" : null, align: Align.End, trigger: t => t.Button([Button.GhostMd, IconOnly], icon: "ellipsis", ariaLabel: "More"), contentStyle: ["default", "w-64"], content: menu =>
    {
        const string item = "min-h-11 text-base";
        menu.Button([Menu.Item, item], "Save this version", icon: "bookmark", onClick: Choose(SaveVersionAsync));
        menu.Button([Menu.Item, item], "Compare versions", icon: "scale", disabled: Board.Versions.Count == 0, disabledReason: "Nothing is saved yet", onClick: Choose(async () => _isComparing.Value = true));
        menu.ActionButton([Menu.Item, item, "w-full justify-start"], action: ActionKind.DownloadFile, options: new DownloadFileActionOptions { FileName = $"{FileNameOf(Board.Business.Name)}.pdf", UrlProvider = MakeSummaryAsync }, text: "One page as a PDF", onActionComplete: async _ => _menu.Value = null);
        menu.Box([Menu.Separator]);

        if (IsMine)
        {
            menu.Button([Menu.ItemDestructive, item], "Delete this business", icon: "trash-2", onClick: Choose(async () => _isDeleting.Value = true));
        }

        menu.Button([Menu.ItemDestructive, item], "Delete my data", icon: "user-x", onClick: Choose(async () => _isErasing.Value = true));
    });

    /// <summary>Does what a menu's entry says, and closes the menu.</summary>
    private Func<Task> Choose(Func<Task> what) => () =>
    {
        _menu.Value = null;
        return what();
    };

    private static string FileNameOf(string name) => string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' ? c : '-')).Trim() is { Length: > 0 } fine ? fine : "business";

    private void Picture(UIView view)
    {
        if (_season.Value is not { } season)
        {
            return;
        }

        var board = Board;
        var date = season.Now.From.AddDays(Math.Min(_day.Value, season.NowResult.Days.Count - 1));
        var signs = new List<PlaceNodes.Sign> { SignOf(season.Now, season.NowResult, _outlook.Value?.Now, season.Then == null ? "" : "Now", season.ThenResult) };

        if (season is { Then: { } then, ThenResult: { } result } && board.WhatIf is { } change)
        {
            signs.Add(SignOf(then, result, _outlook.Value?.Then, change.Say(season.Now), season.NowResult));
        }

        view.Place(season.Now, signs, Words.ShortDate(date), app.Clients.Count > 1, $"{season.Now.Name}. {Telling.Plain(season.Now, season.NowResult, season.ThenResult)}", async () => await SendDaysAsync(ReactiveScope.ClientId), ["min-h-0 w-full flex-1"], key: "place");
    }

    private static PlaceNodes.Sign SignOf(Business business, SeasonResult result, Spread? spread, string title, SeasonResult? other)
    {
        var left = result.Ledger.Result;
        var difference = other == null ? 0 : left - other.Ledger.Result;
        var size = Math.Max(1, Math.Max(Math.Abs(left), other == null ? 0 : Math.Abs(other.Ledger.Result)));
        var risk = spread == null ? "" : $" · {(spread.Losing == 0 ? "none" : Words.Number(spread.Losing))} of {spread.Seasons} {business.Period}s lose{(spread.Losing > 1 ? "" : "s")} money";
        return new PlaceNodes.Sign(title, business.Money.Round(left), $"{(left < 0 ? "lost in" : "left after")} a {business.Period}{risk}", Math.Clamp((double)difference / size * 1.4, -1, 1));
    }

    private void Dock(UIView view)
    {
        if (_season.Value is not { } season)
        {
            return;
        }

        view.Column(["w-full shrink-0 items-center gap-2 px-3 pb-3 md:gap-3 md:px-6 md:pb-5"], key: "dock", content: dock =>
        {
            Said(dock);
            dock.Box(["flex w-full max-w-6xl flex-col gap-x-8 gap-y-1 rounded-2xl bg-card px-4 pb-1 pt-3 md:flex-row md:items-end md:pt-4"], key: "controls", content: row =>
            {
                Lever(row, season);
                row.Row(["min-w-0 flex-1 items-start gap-1"], key: "days", content: days =>
                {
                    var isPaused = _isPaused.Value;
                    days.Button([Button.GhostMd, "size-11 shrink-0 rounded-full p-0"], icon: isPaused ? "play" : "pause", ariaLabel: isPaused ? "Go on" : "Pause", onClick: () => PauseAsync(!isPaused));
                    days.Season(season, _day.Value, GoToDayAsync, ["min-w-0 flex-1"], key: "season");
                });
                row.Button([Button.GhostMd, "h-11 shrink-0 gap-2 rounded-full px-3 max-md:hidden", _isLooking.Value ? "bg-muted" : ""], key: "cards", onClick: async () => _isLooking.Value = !_isLooking.Value, content: CardsButton);
            });
            Asks(dock, season);
        });
    }

    private void CardsButton(UIView view)
    {
        view.Icon(["size-5"], name: "sliders-horizontal");
        view.Text([], $"{Dials.Guessed(Board.Business)} guesses");
    }

    /// <summary>What happened, and what to do with the change.</summary>
    private void Said(UIView view)
    {
        var told = _told.Value;
        var hasChange = Board.WhatIf != null;
        view.Box(["flex w-full max-w-4xl flex-col items-center justify-center gap-x-4 gap-y-2 text-center md:flex-row"], key: "said", content: row =>
        {
            row.Column(["min-w-0 gap-0.5"], props: new Dictionary<string, object> { ["role"] = "status" }, content: text =>
            {
                if (_working.Value is { } working)
                {
                    text.Row(["items-center justify-center gap-2 font-semibold"], key: "working", content: w =>
                    {
                        w.Spinner(["size-4"]);
                        w.Text([], working);
                    });
                    return;
                }

                if (told.Text.Length == 0)
                {
                    text.Heading(["font-heading text-lg font-semibold leading-tight md:text-2xl"], text: "Describe a business, watch it run, ask what if", level: 1);
                    return;
                }

                text.Text(["font-medium leading-snug text-pretty md:text-lg"], told.Text);

                if (!hasChange)
                {
                    RestsOn(text);
                }

                if (told.Cannot.Length > 0)
                {
                    text.Text(["text-sm leading-snug text-muted-foreground"], told.Cannot);
                }
            });

            if (hasChange)
            {
                row.Row(["shrink-0 gap-2"], key: "decide", content: decide =>
                {
                    decide.Button([Button.PrimarySm, Round, "h-10 px-4"], "Keep it", onClick: KeepChangeAsync);
                    decide.Button([Button.SecondarySm, Round, "h-10 px-4", Clear], "Drop it", onClick: DropChangeAsync);
                });
            }
        });
    }

    /// <summary>A result that is mostly guessed says so at once, with the two guesses that decide it.</summary>
    private void RestsOn(UIView view)
    {
        var business = Board.Business;
        var guessed = Dials.Guessed(business);

        if (guessed * 2 <= Dials.On(business).Count())
        {
            return;
        }

        view.Row(["flex-wrap items-center justify-center gap-x-1.5 text-sm text-muted-foreground"], key: "rests", content: row =>
        {
            var heavy = Heaviest;
            row.Text([], $"This result is based on {guessed} guesses.{(heavy.Count > 0 ? " The two that matter most:" : "")}");

            foreach (var dial in heavy)
            {
                row.Button([Button.GhostSm, "h-9 px-1.5 text-sm font-semibold text-foreground underline underline-offset-4"], key: dial.ToString(), text: Words.ShortName(dial, business), onClick: async () => _isLooking.Value = true);
            }
        });
    }

    /// <summary>The one slider that shows at once why something matters.</summary>
    private void Lever(UIView view, Season season)
    {
        var dial = Ideas.Lever(season.Now);
        var (least, most, step) = Ideas.Reach(dial, season.Now);
        var value = (season.Then ?? season.Now)[dial];
        view.Box(["w-full shrink-0 md:w-60"], key: $"lever {dial}", content: box => Slide(box, dial, Words.ShortName(dial, season.Now), Words.Of(dial, season.Now, value), value, least, Math.Max(most, value), step, async v => Turn(season.Now, dial, v)));
    }

    private void Slide(UIView view, Dial dial, string name, string shown, double value, double least, double most, double step, Func<double, Task> onChange)
    {
        var holder = _held.Value is { } held && held.Dial == dial && held.Person != ReactiveScope.ClientId ? Colours[_hands.ColourOf(held.Person)] : null;
        view.Column(["w-full gap-1"], content: column =>
        {
            column.Row(["items-baseline justify-between gap-3"], content: row =>
            {
                row.Text(["min-w-0 leading-snug"], name);
                row.Text(["shrink-0 rounded px-1 font-semibold tabular-nums", holder != null ? $"bg-[{holder}] text-white" : ""], shown);
            });
            column.Slider(value, ["default", "h-9"], min: least, max: most, step: step, ariaLabel: name, onValueChange: onChange, onValueCommit: async _ => await LetGoAsync());
        });
    }

    /// <summary>The colours of people's hands, as in frontend-node/src/lib/place/look.ts.</summary>
    private static readonly string[] Colours = ["#2C6FB3", "#D9577E", "#2F8F6B", "#6A58B8", "#8A4B32", "#1F8F98"];

    private void Asks(UIView view, Season season)
    {
        view.Row(["w-full max-w-6xl gap-2 overflow-x-auto md:justify-center [scrollbar-width:none]"], key: "ideas", content: row =>
        {
            row.Button([Button.SecondarySm, "h-10 shrink-0 gap-2 px-4 md:hidden", Round, Clear], key: "cards", onClick: async () => _isLooking.Value = true, content: CardsButton);

            foreach (var idea in Ideas.For(season.Now))
            {
                row.Button([Button.SecondarySm, "h-10 shrink-0 px-4", Round, Clear], key: idea.Text, text: idea.Text, onClick: () => TryAsync(season.Now, idea));
            }
        });
        Field(view);
    }

    private void Field(UIView view)
    {
        var isBusy = _working.Value != null;
        view.Box(["w-full max-w-2xl"], key: "ask", content: box => box.Composer(["default", "w-full border-0 bg-card"], key: "field", value: _words.Value, placeholder: "Your business, or what if", ariaLabel: "Describe your business, or ask what if", maxRows: 4, busy: isBusy, sendLabel: "Send",
            onValueChange: async text => _words.Value = text, onSubmit: SayAsync, onTalk: SayAsync));
    }
}
