public partial class ParleyApp
{
    private static readonly SelectOption[] LanguageOptions = [.. Languages.All.Select(l => new SelectOption(l.Code, l.Name))];

    // Messages shown as information and not as an error, because nothing broke: a daily limit, or a line that the check refused
    private static readonly HashSet<string> Calm = ["refused", "unchecked", "nameRefused", "nameUnchecked", "dayUsed", "namesUsed", "micDayUsed", "voiceDayUsed", "micSlept", "tables"];

    private void Render(UIView view)
    {
        if (Room.Length == 0)
        {
            // The page goes to a new table at once, unless the person has opened too many today
            if (_problem.Value is { } why)
            {
                var locale = _languageDraft.Value;
                view.Column(["h-dvh w-full items-center justify-center bg-background p-6 text-foreground"], props: Direction(locale), content: view =>
                    view.Text(["block max-w-xs text-center text-base"], Say(why, locale)));
            }

            return;
        }

        var table = _table.Value;
        var mine = Mine;
        var language = mine?.Language ?? _languageDraft.Value;

        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            // A line shows when its turn to be heard comes, so eyes and ears get the same words
            var said = Rules.ShownTo(table, mine?.Id, language, _now.Value);
            var live = _live.Value;
            view.Table(table.Seats, mine?.Id, mine == null ? Rules.FreePlate(table) : null, [.. live.Keys], mine == null ? null : live.GetValueOrDefault(mine.Id), said, table.Lines.FirstOrDefault(l => l.IsChecked && l.Number == _now.Value), language, Say("ai", language), SeatTag);

            if (mine == null)
            {
                Welcome(view, language);
            }
            else
            {
                Corner(view, table, mine);
                Bottom(view, mine);
            }
        });
    }

    private void Problem(UIView view, string language)
    {
        if (_problem.Value is { } problem)
        {
            // The table's lines are drawn behind it, and an alert alone lets them show through
            view.Box(["rounded-xl bg-card shadow-lg"], key: "problem", content: view =>
                view.Alert(Say(problem, language), tone: Calm.Contains(problem) ? SemanticTone.Info : SemanticTone.Error, onDismiss: async () => _problem.Value = null, key: "alert"));
        }
    }

    private void Welcome(UIView view, string language) =>
        view.Column(["absolute inset-x-0 bottom-0 top-[34dvh] landscape:top-0 items-center justify-center overflow-y-auto p-4"], key: "welcome", content: view =>
            view.Column(["my-auto w-full max-w-xs gap-4 rounded-3xl bg-card p-6 shadow-xl"], props: Direction(language), content: view =>
            {
                view.Column(["gap-1"], content: view =>
                {
                    view.Heading(["text-3xl font-semibold tracking-tight"], text: "Parley", level: 1);
                    view.Text(["block text-base text-muted-foreground"], Say("intro", language));
                });

                Problem(view, language);
                view.TextField(["default", "bg-muted"], label: Say("name", language), bind: _nameDraft, key: "name", onSubmit: async _ => await SitAsync());
                view.Select(triggerStyle: ["default", "bg-muted"], label: Say("language", language), options: LanguageOptions, bind: _languageDraft, key: "language");
                view.Select(triggerStyle: ["default", "bg-muted"], label: Say("voice", language), options: [new SelectOption("high", Say("high", language)), new SelectOption("low", Say("low", language))], bind: _voiceDraft, key: "voice");
                view.Button([Button.PrimaryLg, "w-full"], Say("seat", language), key: "sit", onClick: SitAsync);
                About(view, language);
            }));

    /// <summary>Where sound and words go, and the way to delete what is kept. On the first screen, for guests too.</summary>
    private void About(UIView view, string language)
    {
        view.Column(["gap-1"], key: "about", content: view =>
        {
            view.Text(["block text-xs text-muted-foreground"], Say("aboutShort", language));
            view.Row(["flex-wrap items-center gap-x-3"], content: view =>
            {
                view.Popover(align: Align.Start, key: "where", contentStyle: ["max-w-xs rounded-2xl bg-card p-4 shadow-xl"],
                    trigger: view => view.Button([Button.LinkSm, "h-auto p-0 text-xs"], Say("where", language), key: "open"),
                    content: view => view.Text(["block text-sm text-foreground"], Say("about", language), props: Direction(language)));
                view.Button([Button.LinkSm, "h-auto p-0 text-xs"], Say("forget", language), key: "forget", onClick: async () => _isForgetting.Value = true);
            });
        });

        view.OnlyHumansAct(view =>
            view.AlertDialog(key: "forgetting", open: _isForgetting.Value, onOpenChange: async isOpen => _isForgetting.Value = isOpen, title: Say("forget", language), description: Say("forgetAsk", language),
                cancelLabel: Say("cancel", language), actionLabel: Say("forgetDo", language), destructive: true, onAction: ForgetMeAsync));
    }

    private void Corner(UIView view, Table table, Seat mine)
    {
        var language = mine.Language;

        view.Row(["absolute right-2 top-2 z-10 items-center gap-1 md:right-4 md:top-4"], key: "corner", content: view =>
        {
            view.Popover(align: Align.End, key: "invite", contentStyle: ["rounded-2xl bg-card p-4 shadow-xl"],
                trigger: view => view.Button([Button.GhostSm, "gap-2"], key: "open", ariaLabel: Say("invite", language), content: view =>
                {
                    view.Icon(["size-4"], name: "user-plus");
                    view.Text(["max-md:hidden"], Say("invite", language));
                }),
                content: view =>
                {
                    var url = app.JoinUrl(new { room = Room });
                    view.Column(["items-center gap-3"], content: view =>
                    {
                        view.QR(["w-48 h-48"], value: url);
                        view.ActionButton([Button.PrimaryMd, "w-full"], text: Say(_isCopied.Value ? "copied" : "invite", language), options: new CopyToClipboardActionOptions { Text = url },
                            onActionComplete: async _ => _isCopied.Value = true, key: "copy");
                    });
                });
            view.Switch(value: table.HasGuests, label: Say("guests", language), key: "guests", onValueChange: async on => Invite(on));
            MyLines(view, table, mine);
            view.Popover(align: Align.End, key: "leaving", contentStyle: ["rounded-2xl bg-card p-3 shadow-xl"],
                trigger: view => view.Button([Button.GhostSm], key: "leave", ariaLabel: Say("leave", language), content: view => view.Icon(["size-4"], name: "log-out")),
                content: view => view.Column(["gap-2"], props: Direction(language), content: view =>
                {
                    view.Button([Button.PrimaryMd, "w-full"], Say("leave", language), key: "go", onClick: async () => LeaveAs(withLines: false));
                    view.Button([Button.OutlineMd, "w-full"], Say("leaveAndRemove", language), key: "goWithLines", onClick: async () => LeaveAs(withLines: true));
                }));
        });
    }

    private void LeaveAs(bool withLines)
    {
        _isMicOn.Value = false;
        Leave(ReactiveScope.UserId, withLines);
    }

    /// <summary>What the person said, each line with a way to take it back from everybody.</summary>
    private void MyLines(UIView view, Table table, Seat mine)
    {
        var language = mine.Language;
        var lines = table.Lines.Where(l => l.SeatId == mine.Id).Reverse().ToList();

        view.Popover(align: Align.End, key: "mine", contentStyle: ["w-72 rounded-2xl bg-card p-3 shadow-xl"],
            trigger: view => view.Button([Button.GhostSm], key: "open", ariaLabel: Say("mine", language), content: view => view.Icon(["size-4"], name: "eraser")),
            content: view => view.Column(["gap-2"], props: Direction(language), content: view =>
            {
                view.Text(["block text-sm font-semibold"], Say("mine", language));

                if (lines.Count == 0)
                {
                    view.Text(["block text-sm text-muted-foreground"], Say("nothingSaid", language));
                    return;
                }

                view.Column(["max-h-64 gap-1 overflow-y-auto"], content: view =>
                {
                    foreach (var line in lines)
                    {
                        view.Row(["items-start gap-2"], key: $"line-{line.Number}", content: view =>
                        {
                            view.Text(["block min-w-0 flex-1 break-words text-sm"], line.Original);
                            view.Button([Button.GhostSm, "shrink-0"], key: "remove", ariaLabel: Say("remove", language), onClick: async () => Change(t => Rules.TakeBack(t, ReactiveScope.UserId, line.Number)), content: view => view.Icon(["size-4"], name: "x"));
                        });
                    }
                });

                view.Button([Button.OutlineSm, "w-full"], Say("removeAll", language), key: "removeAll", onClick: async () => Change(t => Rules.TakeBackAll(t, ReactiveScope.UserId)));
            }));
    }

    private void Bottom(UIView view, Seat mine)
    {
        var language = mine.Language;

        view.Column(["absolute inset-x-0 bottom-0 z-10 mx-auto w-full max-w-xl gap-2 p-3 md:p-6 landscape:max-lg:max-w-md landscape:max-lg:p-2"], key: "bottom", props: Direction(language), content: view =>
        {
            Problem(view, language);
            view.Composer(["default", "rounded-3xl border-0 bg-card shadow-lg"], key: "say", placeholder: Say("say", language), ariaLabel: Say("say", language), sendLabel: Say("send", language), maxRows: 3,
                leading: view => view.MicToggleButton([Button.PrimaryMd, "size-10 rounded-full p-0", _isMicOn.Value ? "bg-[#F28A66] text-foreground hover:bg-[#F28A66]" : ""], key: $"mic-{_micTurn.Value}", ariaLabel: Say(_isMicOn.Value ? "micOff" : "mic", language),
                    permissionText: "", permissionDeniedText: "",
                    onCaptureStart: async _ => _isMicOn.Value = true, onCaptureStop: async _ => _isMicOn.Value = false,
                    onPermissionChanged: async e => _problem.Value = e.State is MediaPermissionState.Denied or MediaPermissionState.Unavailable ? "blocked" : null,
                    content: view => view.Icon(["size-5"], name: "mic")),
                onSubmit: words => SpeakAsync(mine.Id, words, mine.Id));
        });
    }

    private static Dictionary<string, object> Direction(string language) => new() { ["dir"] = language == "ar" ? "rtl" : "ltr", ["lang"] = language };
}
