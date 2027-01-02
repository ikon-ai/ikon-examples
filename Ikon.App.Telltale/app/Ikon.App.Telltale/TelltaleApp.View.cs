/// <summary>The page. A wide page is the wall with the shift lead beside it. A narrow one is for the person on the floor: their line, its alert and two buttons.</summary>
public partial class TelltaleApp
{
    private const string Label = "font-heading text-[12px] font-semibold uppercase tracking-[0.16em] text-muted-foreground";
    private const string Note = "text-[13px] leading-snug text-muted-foreground";
    private const string Quiet = "h-8 rounded px-2.5 text-[13px] font-medium text-muted-foreground hover:bg-muted hover:text-foreground";
    private const string Solid = "bg-brand-solid text-primary-foreground hover:bg-brand-solid hover:opacity-90";
    private const string Outline = "border border-border bg-transparent text-foreground hover:bg-muted";
    private const string Field = "border-border bg-muted focus-visible:border-muted-foreground focus-visible:ring-1 focus-visible:ring-muted-foreground";
    private const string Amber = "text-[#F5B544]";
    private const string Red = "text-[#FF5747]";
    private const string Cyan = "text-[#6FC3D8]";

    private static readonly ClientAudioCaptureOptions Microphone = new() { AutoGainControl = true, EchoCancellation = true, NoiseSuppression = true };

    private readonly ClientReactive<bool> _isMenu = new(false);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isNote = new(false);
    private readonly ClientReactive<bool> _isLog = new(false);
    private readonly ClientReactive<bool> _isRecording = new(false);

    // The line a narrow page shows
    private readonly ClientReactive<int> _line = new(-1);

    private void Render(UIView view)
    {
        if (app.Clients[ReactiveScope.ClientId] is not { } client)
        {
            return;
        }

        var wall = _wall.Value;
        var isOwner = IsOwner(client.UserId);
        var hears = _hears.Value;
        var isDialog = _isMenu.Value || _isAbout.Value || _isNote.Value || _isLog.Value || _isRecording.Value || _isNaming.Value;

        view.Column(["h-dvh w-full gap-0 overflow-hidden bg-background text-foreground"], content: view =>
        {
            Header(view, wall, hears);

            // A dialog covers the page, so while one is open it shows what went wrong itself
            if (_problem.Value is { } problem && !isDialog)
            {
                view.Box(["shrink-0 px-3 pb-2 lg:px-4"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Warning, onDismiss: async () => _problem.Value = null));
            }

            if (Room.Length == 0 || wall.Phase != Phase.Running)
            {
                Door(view, wall);
            }
            else
            {
                // A narrow page follows the line with the worst open finding until its person picks one
                var line = _line.Value >= 0 ? _line.Value : wall.Findings.Count > 0 ? wall.Findings[0].Line : 0;

                view.Box(["flex min-h-0 w-full flex-1 flex-col lg:flex-row"], key: "plant", content: view =>
                {
                    view.Column(["shrink-0 gap-0 lg:hidden"], key: "floor", content: view => Floor(view, wall, line));

                    view.Box(["min-h-[220px] min-w-0 flex-1"], key: "wall", content: view =>
                        view.Wall(wall, line, _answer.Value, WallOpenedAsync, async picked => _line.Value = Math.Clamp(picked, 0, Plants.Lines - 1)));

                    view.Column(["shrink-0 gap-0 border-border lg:h-full lg:w-[404px] lg:border-l xl:w-[440px]"], key: "side", content: view =>
                    {
                        view.Column(["hidden min-h-0 flex-1 gap-0 lg:flex"], key: "lead", content: view => Lead(view, wall));
                        Composer(view);
                    });
                });
            }

            MenuDialog(view, wall, isOwner);
            NameDialog(view);
            LogDialog(view, wall);
            NoteDialog(view, wall, isOwner);
            RecordingDialog(view, wall);
            AboutDialog(view, wall);
        });
    }

    private void Header(UIView view, WallView wall, bool hears) =>
        view.Row(["h-12 w-full shrink-0 items-center justify-between gap-3 border-b border-border px-3 lg:px-4"], key: "header", content: view =>
        {
            view.Row(["min-w-0 items-center gap-3"], content: view =>
            {
                view.Text(["shrink-0 font-heading text-[17px] font-bold uppercase tracking-[0.26em] text-foreground"], "Telltale");

                if (wall.Phase == Phase.Running)
                {
                    // Nobody should take these readings for a real plant's
                    view.Text([Label, "shrink-0 rounded border border-border px-1.5 py-0.5"], wall.Kind);

                    if (wall.People.Count > 0)
                    {
                        view.Row(["hidden min-w-0 items-center gap-1.5 md:flex"], key: "people", content: view =>
                        {
                            view.Box(["size-1.5 shrink-0 rounded-full bg-[#6FC3D8]"]);
                            // The names passed their safety check. A feedback screenshot leaves them out all the same
                            view.Text(["truncate text-[13px] text-muted-foreground"], wall.People.Count <= 3 ? string.Join(", ", wall.People) : $"{string.Join(", ", wall.People.Take(2))} and {wall.People.Count - 2} more",
                                props: new Dictionary<string, object> { ["data-ikon-private"] = "true" });
                        });
                    }
                }
            });

            view.Row([Layout.Row.Actions, "shrink-0 items-center gap-1"], content: view =>
            {
                if (Room.Length > 0 && wall.Phase == Phase.Running)
                {
                    view.Button([Button.GhostSm, hears ? Quiet : $"h-8 rounded border border-[#F5B544] px-2.5 text-[13px] font-semibold {Amber} hover:bg-muted", "gap-1.5"], key: "sound",
                        ariaLabel: hears ? "Turn the shift lead's voice off" : "Turn the shift lead's voice on", onClick: () => SoundAsync(!hears), content: view =>
                        {
                            view.Icon(["size-4"], name: hears ? "volume-2" : "volume-x");
                            view.Text(text: hears ? "Sound on" : "Sound");
                        });
                    view.Button([Button.GhostSm, Quiet, "hidden lg:inline-flex"], "Handover", key: "note", onClick: async () => _isNote.Value = true);
                }

                view.Button([Button.GhostSm, Quiet, "gap-1.5"], key: "menu", ariaLabel: "Menu", onClick: async () => _isMenu.Value = true, content: view =>
                {
                    view.Icon(["size-4"], name: "menu");
                    view.Text(["hidden md:inline"], "Menu");
                });
            });
        });

    private void Door(UIView view, WallView wall) =>
        view.Column(["min-h-0 flex-1 items-center justify-center gap-4 px-6 text-center"], key: "door", content: view =>
        {
            if (Room.Length == 0)
            {
                if (_isDoorShut.Value)
                {
                    view.Text(["font-heading text-2xl font-semibold"], "Your plant can't be opened right now");
                    view.Button([Button.PrimaryMd, Solid], "Try again", key: "door-again", onClick: TryTheDoorAgainAsync);
                }
                else
                {
                    view.Text(["font-heading text-2xl font-semibold"], "Opening your plant");
                    view.Text(["max-w-sm text-sm text-muted-foreground"], "Your plant has three simulated production lines, and faults develop on them.");

                    if (_ownPlant.Value is { Length: > 0 } own)
                    {
                        view.Door(own, "Open your plant", opensByItself: true);
                    }
                }

                return;
            }

            switch (wall.Phase)
            {
                case Phase.Gone:
                    view.Text(["font-heading text-2xl font-semibold"], _isErased.Value ? "Your data is deleted" : "This plant is closed");
                    view.Text(["max-w-sm text-sm text-muted-foreground"], _isErased.Value ? "Your plant, its link and your name are gone. The counts of what you used stay until the day after tomorrow." : "The owner deleted this plant, or nobody opened it for 90 days.");
                    view.Door("", "Open a plant of your own", opensByItself: false);
                    break;
                case Phase.Unreachable:
                    view.Text(["font-heading text-2xl font-semibold"], "The plant can't be reached right now");
                    view.Door(Room, "Try again", opensByItself: false);
                    break;
                default:
                    view.Text([Label], "Starting the plant");
                    break;
            }
        });

    private static string StageWord(Stage stage) => stage switch
    {
        Stage.Early => "Early",
        Stage.Rising => "Rising",
        _ => "Alarm",
    };

    private static string StateWord(LineView line) => line.IsTripped ? "Tripped" : line.IsStopped ? "Stopped" : line.IsSlowed ? "Slowed" : line.IsLearning ? "Learning" : "Running";

    /// <summary>The top of a narrow page: which line, and what is open on it.</summary>
    private void Floor(UIView view, WallView wall, int line)
    {
        view.Row(["w-full items-center justify-between gap-2 border-b border-border px-3 py-2"], key: "lines", content: view =>
        {
            view.Tabs(value: line.ToString(CultureInfo.InvariantCulture), ariaLabel: "Line", listStyle: [Tabs.NavList, "w-auto gap-1 border-0"], triggerStyle: [Tabs.NavTriggerMd, "h-9 rounded px-3 font-heading text-[13px] font-semibold uppercase tracking-[0.14em]"],
                onValueChange: async value => _line.Value = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var picked) ? Math.Clamp(picked, 0, Plants.Lines - 1) : 0,
                tabs: [.. Enumerable.Range(0, Plants.Lines).Select(l => new TabItem(l.ToString(CultureInfo.InvariantCulture), $"Line {l + 1}{(wall.Findings.Any(f => f.Line == l) ? " •" : "")}"))]);
            view.Text([Label, wall.Lines[line].IsStopped ? Red : ""], StateWord(wall.Lines[line]) + (wall.Lines[line].StopLeft > 0 ? $" {wall.Lines[line].StopLeft} s" : ""));
        });

        var open = wall.Findings.Where(f => f.Line == line).ToList();

        if (open.Count == 0)
        {
            view.Row(["items-center gap-2 border-b border-border px-3 py-3"], key: "calm", content: view =>
            {
                view.Box(["size-2 shrink-0 rounded-full bg-[#6FC3D8]"]);
                view.Text(["text-[15px] text-muted-foreground"], wall.Lines[line].IsStopped ? "This line is stopped. It starts again by itself." : "This line has no open findings.");
            });
            return;
        }

        view.Box(["border-b border-border px-3 py-3"], key: "alert", content: view => Finding(view, wall, open[0], isLarge: true, isFloor: true));
    }

    /// <summary>The side of a wide page: what is open, with the shift lead's sentence for each, the lines, and the shift log.</summary>
    private void Lead(UIView view, WallView wall)
    {
        view.Row(["h-10 shrink-0 items-center justify-between border-b border-border px-4"], key: "lead-head", content: view =>
        {
            view.Row(["items-center gap-2"], content: view =>
            {
                view.Box([$"size-2 rounded-full {(wall.Speaking > 0 ? "bg-[#F5B544] motion-safe:animate-pulse" : "bg-border")}"]);
                view.Text([Label], "Shift lead");
            });

            if (wall.Said > 0)
            {
                // How the checks went, so nobody has to take the voice on trust
                view.Text([Note], $"{wall.Said} said · {wall.Rewritten} rewritten · {wall.Replaced} plain");
            }
        });

        view.ScrollArea(["max-h-[58%] shrink-0"], key: "open", content: view =>
            view.Column(["gap-0"], content: view =>
            {
                if (wall.Findings.Count == 0)
                {
                    // A line whose detectors are learning, or that stands, is not watched meanwhile, and the page says which
                    List<string> blind = [.. wall.Lines.Select((l, i) => l.IsStopped ? $"Line {i + 1} is stopped" : l.IsLearning ? $"Line {i + 1} is learning what is normal" : null).OfType<string>()];

                    view.Column(["gap-1 px-4 py-5"], key: "calm", content: view =>
                    {
                        view.Text(["font-heading text-[22px] font-medium leading-tight"], "There are no open findings");
                        view.Text(["text-sm text-muted-foreground"], blind.Count == 0
                            ? "The detectors have found nothing that is still going on. What they find next is shown here, usually minutes before an alarm."
                            : $"{string.Join(", ", blind)}. Until it runs and has learnt, the detectors find nothing new on it. An alarm limit is watched all the same.");
                    });
                }

                for (var i = 0; i < wall.Findings.Count; i++)
                {
                    var finding = wall.Findings[i];
                    view.Box(["border-b border-border px-4 py-3.5"], key: $"finding-{finding.Id}", content: view => Finding(view, wall, finding, isLarge: i == 0, isFloor: false));
                }
            }));

        view.Row(["shrink-0 items-stretch gap-0 border-b border-t border-border"], key: "line-states", content: view =>
        {
            for (var l = 0; l < wall.Lines.Count; l++)
            {
                var (number, line) = (l, wall.Lines[l]);
                view.Column([$"min-w-0 flex-1 gap-1 px-3 py-2 {(l > 0 ? "border-l border-border" : "")}"], key: $"line-{l}", content: view =>
                {
                    view.Row(["items-baseline justify-between gap-1"], content: view =>
                    {
                        view.Text([Label, "text-foreground"], $"Line {number + 1}");
                        view.Text([Label, line.IsStopped ? Red : line.IsSlowed ? Amber : ""], StateWord(line) + (line.StopLeft > 0 ? $" {line.StopLeft} s" : ""));
                    });

                    if (wall.TakesOrders && !line.IsStopped)
                    {
                        view.Row(["gap-1.5"], content: view =>
                        {
                            view.Button([Button.GhostSm, Outline, "h-7 min-w-0 flex-1 rounded px-1 text-[12px]"], line.IsSlowed ? "Full speed" : "Slow", key: "speed", ariaLabel: $"{(line.IsSlowed ? "Full speed on" : "Slow")} line {number + 1}",
                                onClick: () => ActAsync(line.IsSlowed ? Act.FullSpeed : Act.Slow, number, wall.Shift));
                            StopButton(view, wall.Shift, number, 0, [Button.GhostSm, Outline, "h-7 rounded px-2 text-[12px]"], "Stop", "strip");
                        });
                    }
                });
            }
        });

        view.Row(["h-9 shrink-0 items-center justify-between px-4"], key: "log-head", content: view =>
        {
            view.Text([Label], $"Shift {wall.Shift} log");
            view.Text([Note], wall.Log.Count == 0 ? "" : $"{wall.Log.Count} {(wall.Log.Count == 1 ? "line" : "lines")}");
        });
        view.ScrollArea(["min-h-0 flex-1"], key: "log", autoScroll: true, autoScrollKey: wall.Log.Count, content: view => LogRows(view, wall.Log, "Nothing has happened in this shift yet. The log shows what the detectors find, who takes each finding and how it ends."));
    }

    private static string ToneOf(string tone) => tone switch
    {
        "found" => Amber,
        "alarm" => Red,
        "person" => Cyan,
        _ => "text-muted-foreground",
    };

    private void LogRows(UIView view, ImmutableList<LogView> rows, string empty) =>
        view.Column(["gap-0 px-4 pb-3"], content: view =>
        {
            if (rows.Count == 0)
            {
                view.Text(["py-2 text-sm text-muted-foreground"], empty);
            }

            foreach (var row in rows)
            {
                view.Row(["items-baseline gap-2 py-[3px]"], key: $"row-{row.Number}", content: view =>
                {
                    view.Text(["w-[38px] shrink-0 font-mono text-[11px] tabular-nums text-muted-foreground"], row.Clock);
                    view.Text([$"w-5 shrink-0 font-heading text-[12px] font-semibold {ToneOf(row.Tone)}"], $"L{row.Line + 1}");

                    // A name in a line passed its safety check before it was shown here. A feedback screenshot leaves the line out all the same
                    view.Text(["min-w-0 text-[13px] leading-snug text-foreground"], row.Text, props: new Dictionary<string, object> { ["data-ikon-private"] = "true" });
                });
            }
        });

    /// <summary>One open finding: where, how far, the sentence, who has it, and what can be done.</summary>
    private void Finding(UIView view, WallView wall, FindingView finding, bool isLarge, bool isFloor)
    {
        var sensor = Plants.Of(finding.Gauge);
        var line = wall.Lines[finding.Line];
        var tone = finding.Stage == Stage.Alarm ? Red : Amber;

        view.Column(["gap-2"], content: view =>
        {
            view.Row(["items-center justify-between gap-2"], content: view =>
            {
                view.Row(["min-w-0 items-baseline gap-2"], content: view =>
                {
                    view.Text([$"shrink-0 font-heading text-[13px] font-bold uppercase tracking-[0.16em] {tone}"], $"Line {finding.Line + 1}");
                    view.Text(["truncate font-heading text-[13px] font-semibold uppercase tracking-[0.12em] text-foreground"], sensor.Short);
                });
                view.Row(["shrink-0 items-center gap-2"], content: view =>
                {
                    if (wall.Speaking == finding.Id)
                    {
                        view.Icon([$"size-3.5 {tone}"], name: "volume-2", ariaLabel: "Being said now");
                    }

                    view.Text([$"rounded border px-1.5 py-px font-heading text-[11px] font-bold uppercase tracking-[0.16em] {tone} {(finding.Stage == Stage.Alarm ? "border-[#FF5747]" : "border-[#F5B544]")}"], StageWord(finding.Stage));
                });
            });

            // The shift lead's sentence once it has been checked, and code's own until then
            view.Text([isLarge ? "font-heading text-[21px] font-medium leading-[1.2] text-foreground" : "text-[14px] leading-snug text-foreground"], finding.Said ?? finding.Plain, key: "sentence");

            view.Row(["flex-wrap items-center gap-x-3 gap-y-1"], content: view =>
            {
                // How far the reading is from normal, as a word. It is no probability
                view.Text([Note, "font-mono text-[12px] tabular-nums"], finding.Clarity.Length == 0 ? finding.Clock : $"{finding.Clock} · {finding.Clarity}");

                if (finding.ToLimit is { } left && finding.Stage != Stage.Alarm)
                {
                    var span = Words.Span(left);
                    view.Text([Note], $"about {span.Count} {span.Unit} to the limit");
                }

                if (finding.Cause != null)
                {
                    view.Text([Note, "text-foreground"], $"Likely: {finding.Cause}");
                }

                if (finding.Said != null)
                {
                    view.Text([Note], finding.How switch { "rewritten" => "rewritten after a check", "plain" => "plain sentence", _ => "checked" });
                }
            });

            if (finding.TakenBy != null || finding.LookBy != null)
            {
                view.Row(["items-center gap-1.5"], key: "taken", content: view =>
                {
                    view.Box(["size-1.5 shrink-0 rounded-full bg-[#6FC3D8]"]);
                    view.Text([$"text-[13px] {Cyan}"], finding.LookBy == null ? $"{finding.TakenBy} has it" : finding.IsSent ? $"{finding.LookBy} sent someone to look" : $"{finding.LookBy} is looking at it",
                        props: new Dictionary<string, object> { ["data-ikon-private"] = "true" });
                });
            }

            if (finding.Stage == Stage.Alarm)
            {
                return;
            }

            var height = isFloor ? "h-12 text-[15px]" : "h-8 text-[13px]";

            view.Row(["flex-wrap items-center gap-2 pt-0.5"], key: "deeds", content: view =>
            {
                if (finding.TakenBy == null)
                {
                    view.Button([Button.PrimarySm, Solid, $"{height} rounded px-3 font-semibold {(isFloor ? "flex-1" : "")}"], isFloor ? "Acknowledge" : "Take it", key: "take", onClick: () => ActAsync(Act.Acknowledge, finding.Line, wall.Shift, finding.Id, finding.Id));
                }

                if (finding.LookBy == null && line.LookLeft == 0 && !line.IsStopped)
                {
                    // On the floor it is the person themselves who goes. At the wall, somebody is sent
                    view.Button([Button.GhostSm, Outline, $"{height} rounded px-3 {(isFloor ? "flex-1" : "")} {Suggested(finding, Deed.Look)}"], isFloor ? "I'm looking at it" : "Send someone to look", key: "look",
                        onClick: () => ActAsync(isFloor ? Act.Looking : Act.SendToLook, finding.Line, wall.Shift, about: finding.Id));
                }

                if (!isFloor && wall.TakesOrders && !line.IsStopped)
                {
                    if (!line.IsSlowed)
                    {
                        view.Button([Button.GhostSm, Outline, $"{height} rounded px-3 {Suggested(finding, Deed.Slow)}"], "Slow the line", key: "slow", onClick: () => ActAsync(Act.Slow, finding.Line, wall.Shift, about: finding.Id));
                    }

                    // Stopping is offered here once the reading is half-way to its limit. Before that it is on the line's own strip
                    if (finding.Stage == Stage.Rising)
                    {
                        StopButton(view, wall.Shift, finding.Line, finding.Id, [Button.GhostSm, Outline, $"{height} rounded px-3 {Suggested(finding, Deed.Stop)}"], "Stop the line", "card");
                    }
                }
            });

            // A suggestion that has been followed is not repeated
            if (finding.Suggested is { } deed && !(deed == Deed.Look && (finding.LookBy != null || line.LookLeft > 0)) && !(deed == Deed.Slow && line.IsSlowed))
            {
                view.Text([Note], $"The shift lead suggests: {Words.DeedName(deed).ToLowerInvariant()}{(deed == Deed.Stop ? ", which a person confirms" : "")}", key: "suggested");
            }

            if (!wall.TakesOrders && !isFloor)
            {
                view.Text([Note], "These readings are played back, so a line can't be slowed or stopped here. Taking a finding and sending someone to look are noted in the log.");
            }
        });
    }

    private static string Suggested(FindingView finding, Deed deed) => finding.Suggested == deed ? "border-[#F5B544]" : "";

    /// <summary>Stopping a line is never done by one press, and never by anything but a person: the page asks, and a person confirms.</summary>
    private void StopButton(UIView view, int shift, int line, int about, string[] style, string text, string where) =>
        view.OnlyHumansCan(what: "stop a line", content: view => view.AlertDialog(
            key: $"stop-{where}-{line}",
            trigger: view => view.Button(style, text, ariaLabel: $"Stop line {line + 1}"),
            title: $"Stop line {line + 1}?", description: $"The line stops for {SimFeed.RepairSeconds} seconds while any fault on it is repaired, and then starts again by itself. Everybody on this wall sees that you stopped it.",
            cancelLabel: "Keep it running", actionLabel: "Stop the line", destructive: true, onAction: () => ActAsync(Act.Stop, line, shift, about: about)));

    /// <summary>Where the shift lead is asked, and where it answers this page. It stays through everything, so a button that is held is never taken away.</summary>
    private void Composer(UIView view) =>
        view.Column(["w-full shrink-0 gap-2 border-t border-border bg-card px-3 py-2.5 lg:px-4"], key: "composer", content: view =>
        {
            if (_answer.Value is { } answer)
            {
                view.Row(["items-start justify-between gap-2"], key: "answer", content: view =>
                {
                    view.Column(["min-w-0 gap-1"], content: view =>
                    {
                        if (answer.Question.Length > 0)
                        {
                            view.Text(["text-[12px] text-muted-foreground"], $"You asked: {answer.Question}", props: new Dictionary<string, object> { ["data-ikon-private"] = "true" });
                        }

                        view.Text([answer.Text == null ? "text-[14px] text-muted-foreground motion-safe:animate-pulse" : "text-[15px] leading-snug text-foreground"],
                            answer.Text ?? (answer.Question.Length == 0 ? "Listening" : "Looking at the readings"), key: "answer-text");

                        if (answer.Text != null && answer.IsFromReadings && answer.Line >= 0)
                        {
                            view.Text([Note, Cyan], answer.Gauge is { } gauge ? $"Lit on the wall: line {answer.Line + 1}, {Plants.Of(gauge).Short.ToLowerInvariant()}" : $"Lit on the wall: line {answer.Line + 1}");
                        }
                    });

                    if (answer.Text != null)
                    {
                        view.Button([Button.GhostSm, Quiet, "size-8 shrink-0 px-0"], key: "answer-close", ariaLabel: "Close the answer", icon: "x", onClick: CloseAnswerAsync);
                    }
                });
            }

            view.Row(["w-full items-center gap-2"], content: view =>
            {
                view.Box(["min-w-0 flex-1"], content: view =>
                    view.TextField(["default", Field, "h-11 w-full rounded px-3 text-[15px]"], key: "ask", placeholder: "What's wrong with line 2?", ariaLabel: "Ask the shift lead",
                        maxLength: Answers.LongestQuestion, bind: _ask, clearOnSubmit: false, onSubmit: _ => AskAsync()));
                view.PushToTalkButton(["default", MicButton.States, "h-11 shrink-0 rounded border border-border bg-muted px-3 text-[13px] font-semibold text-foreground hover:bg-muted disabled:opacity-40"],
                    key: "talk", text: "Hold to ask", permissionText: "Turn on the mic", permissionDeniedText: "Mic is blocked", holdReleaseDelayMs: 250, audioOptions: Microphone);
            });
        });

    private void MenuDialog(UIView view, WallView wall, bool isOwner) =>
        view.Dialog(contentStyle: ["default", "max-w-xs rounded-lg"], title: "Telltale", description: "", open: _isMenu.Value, onOpenChange: async open => _isMenu.Value = open, content: view =>
            view.Column(["gap-1.5"], content: view =>
            {
                ProblemIn(view, "problem-menu");

                void Item(string text, string icon, string key, Func<Task> open) =>
                    view.Button([Button.GhostMd, "h-11 w-full justify-start gap-3 rounded px-3 text-[15px] font-medium hover:bg-muted"], text, key: key, icon: icon, onClick: async () =>
                    {
                        _isMenu.Value = false;
                        await open();
                    });

                if (Room.Length > 0 && wall.Phase == Phase.Running)
                {
                    Item("Your name", "user", "menu-name", OpenNamingAsync);
                    Item("Shift log", "list", "menu-log", async () => _isLog.Value = true);
                    Item("Handover note", "clipboard-list", "menu-note", async () => _isNote.Value = true);
                    Item(isOwner ? "Recording and invite" : "Invite and readings", "share-2", "menu-recording", async () => _isRecording.Value = true);
                }

                Item("About and privacy", "info", "menu-about", async () => _isAbout.Value = true);
                view.Box(["mt-1 border-t border-border pt-2.5"], content: view => DeleteMyData(view));
            }));

    private void DeleteMyData(UIView view)
    {
        if (_isErased.Value)
        {
            view.Text(["block text-sm text-muted-foreground"], "Your data is deleted.", key: "erased");
            return;
        }

        view.OnlyHumansCan(what: "delete data", content: view => view.AlertDialog(key: "erase",
            trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"),
            title: "Delete your data?", description: "Your plant, its link, its handover note and any recording you uploaded are deleted for good, and so is your name. On other people's plants, what you pressed stays in the log as done by somebody. The counts of what you used stay until the day after tomorrow.",
            cancelLabel: "Keep it", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync));
    }

    private void ProblemIn(UIView view, string key)
    {
        if (_problem.Value is { } problem)
        {
            view.Alert(problem, tone: SemanticTone.Warning, key: key, onDismiss: async () => _problem.Value = null);
        }
    }

    private void NameDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-sm rounded-lg"], title: "Your name", description: "Your name is shown beside what you take and do on this wall. Until you give a name, the others see you as an operator with a number.",
            open: _isNaming.Value, onOpenChange: async open => _isNaming.Value = open, content: view =>
                view.Column(["gap-3"], content: view =>
                {
                    ProblemIn(view, "problem-name");
                    view.TextField(["default", Field, "h-11 w-full rounded px-3 text-[15px]"], key: "name", placeholder: "Sam", ariaLabel: "Your name", maxLength: Names.Longest, bind: _nameDraft, clearOnSubmit: false,
                        autoComplete: "nickname", onSubmit: _ => SaveNameAsync());
                    view.Text(["text-[13px] text-muted-foreground"], "A safety check reads the name before anybody else sees it. Use a first name or a call sign, not a full name.");
                    view.Row([Layout.Row.Actions, "items-center justify-between gap-2"], content: view =>
                    {
                        view.Button([Button.OutlineErrorSm], "Remove my name", key: "name-remove", onClick: RemoveNameAsync);
                        view.Button([Button.PrimaryMd, Solid, "rounded"], _isNameBusy.Value ? "Checking" : "Save", key: "name-save", disabled: _isNameBusy.Value, disabledReason: "The name is being checked", onClick: SaveNameAsync);
                    });
                }));

    private void LogDialog(UIView view, WallView wall) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-lg overflow-y-auto rounded-lg"], title: $"Shift {wall.Shift} log", description: "What the detectors found, who took it, what was done and how it ended.",
            open: _isLog.Value, onOpenChange: async open => _isLog.Value = open, content: view => LogRows(view, wall.Log, "Nothing has happened in this shift yet."));

    private void NoteDialog(UIView view, WallView wall, bool isOwner) =>
        view.Dialog(contentStyle: ["default", "max-h-[90dvh] max-w-2xl overflow-y-auto rounded-lg"], title: wall.Note == null ? "Handover" : $"Handover of shift {wall.Note.Shift}",
            description: "The note is written from the shift's log and nothing else. Every figure and time in the note is checked against the log before the note is shown.",
            open: _isNote.Value, onOpenChange: async open => _isNote.Value = open, content: view =>
                view.Column(["gap-4"], content: view =>
                {
                    ProblemIn(view, "problem-note");

                    if (wall.Note is { } note)
                    {
                        view.Text(["font-heading text-[19px] font-medium leading-snug text-foreground"], note.Text, key: "note-text");
                        view.Text([Note], note.IsWriting ? "The shift lead is writing the note. Until it is ready, this is the plain note that code made from the log." : note.IsPlain ? "A plain note, made by code from the log." : "Written by the shift lead and checked against the log.");
                        view.Export($"Telltale handover, shift {note.Shift}", note.Text, note.Rows, note.IsRecorded);
                        view.Box(["rounded border border-border py-2"], content: view => LogRows(view, note.Rows, "Nothing happened in that shift."));
                    }
                    else
                    {
                        view.Text(["text-sm text-muted-foreground"], $"No shift has ended yet. A shift of the simulated plant is {Schedule.ShiftSeconds / 60} minutes long, and a recording is one shift. The plant runs only while somebody watches.");
                    }

                    if (isOwner)
                    {
                        view.Row([Layout.Row.Actions, "items-center gap-3"], content: view =>
                        {
                            view.Button([Button.OutlineSm, "rounded"], "End this shift now", key: "end-shift", onClick: () => EndShiftNowAsync(wall.Shift));
                            view.Text(["text-[13px] text-muted-foreground"], "This writes the shift's handover note and starts the next shift.");
                        });
                    }
                }));

    private void RecordingDialog(UIView view, WallView wall) =>
        view.Dialog(contentStyle: ["default", "max-h-[90dvh] max-w-lg overflow-y-auto rounded-lg"], title: "Invite and readings", description: "",
            open: _isRecording.Value, onOpenChange: async open => _isRecording.Value = open, content: view =>
                view.Column(["gap-4"], content: view =>
                {
                    ProblemIn(view, "problem-recording");
                    view.Column(["gap-2"], content: view =>
                    {
                        view.Text([Label], "Invite");
                        view.Text(["text-sm text-muted-foreground"], "Everybody with this link sees the same plant at the same moment, and can take findings and act on lines.");
                        view.Invite();
                    });
                    view.Column(["gap-2"], content: view =>
                    {
                        view.Text([Label], "Readings");
                        view.Text(["text-sm text-muted-foreground"], "Save the last six minutes of readings as a CSV file. The file has a column of seconds and one column for each sensor, named like L2.vibration.");
                        view.SaveReadings();
                    });

                    if (!IsOwner(ReactiveScope.UserId))
                    {
                        return;
                    }

                    view.Column(["gap-2"], content: view =>
                    {
                        view.Text([Label], "Play a recording");
                        view.Text(["text-sm text-muted-foreground"], "Upload a CSV of the same shape, from 4 minutes to 2 hours and up to 2 MB, with at least 200 rows, and the wall watches it in place of the simulation. Sensors may be missing, and times are seconds or dates written like 2026-03-01 14:05:00. The shift that is running ends with its handover note. A recording can't be slowed or stopped. It is kept with your plant until you delete it.");
                        view.Row(["flex-wrap items-center gap-2"], content: view =>
                        {
                            view.FileUpload([Button.OutlineSm, "h-9 cursor-pointer gap-2 rounded px-3 text-[13px] font-medium"], accept: [".csv", "text/csv", ".txt"], maxFileSize: Csv.LargestBytes, key: "upload", label: "Choose a CSV file", ariaLabel: "Choose a CSV file",
                                onValidationError: async _ => _problem.Value = "That file is too large or not a CSV. A recording can be 2 MB.",
                                onUploadError: async _ => _problem.Value = "The file didn't arrive. Try again.",
                                onUploadComplete: async args =>
                                {
                                    try
                                    {
                                        await UploadedAsync(args.LocalTempFilePath);
                                        _problem.Value = null;
                                    }
                                    catch (UserException refused)
                                    {
                                        // The file arrived and can't be played: its person is told why, here in the dialog
                                        _problem.Value = refused.Message;
                                    }
                                });

                            if (wall.IsRecording)
                            {
                                view.Button([Button.GhostSm, Quiet], "Back to the simulation", key: "simulate", onClick: BackToSimulationAsync);
                            }
                        });

                        if (wall.Notice is { } notice)
                        {
                            // How the file that is playing was read: its pace, and rows that were sorted, left out or missing
                            view.Text(["text-[13px] text-muted-foreground"], notice, key: "recording-notice");
                        }
                    });
                }));

    private void AboutDialog(UIView view, WallView wall) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto rounded-lg"], title: "About Telltale", description: "", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                ProblemIn(view, "problem-about");
                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], wall.IsRecording
                        ? "This wall plays a recording that the plant's owner uploaded: readings from somewhere else, played back. Nothing you press here reaches a machine. Without a recording the plant is a simulation: three production lines made of arithmetic, with faults that develop over minutes. The plant runs only while somebody watches."
                        : "This plant is a simulation: three production lines made of arithmetic, with faults that develop over minutes. No real machine is connected, and nothing you press moves one. Its owner can have the wall play a recording instead, and the page then says RECORDING. The plant runs only while somebody watches.");
                    view.Text(["block"], "Code finds what is going wrong. It checks whether each sensor still moves at all. Most sensors are also watched in one more way: against their own recent level, against line speed, against a twin sensor, or by how fast they change. In the simulation, over 200 runs of each fault on a plant that nobody touched, a wearing bearing, a drifting probe, a clogging filter and a slow leak were each found 5 to 6 minutes before the alarm limit, and a dead sensor 11 seconds after it died. A simulated week of a healthy plant gave no false alarm. A real plant's noise is rougher than this one's.");
                    view.Text(["block"], "After a line is slowed, stopped or started again, and after a part is changed, the detectors learn what is normal anew, which takes two to three minutes. The line says LEARNING meanwhile, and nothing new is found on it except a reading past its alarm limit. A finding on a slowed line stays open until its own readings are back to what is normal at that speed: a slower line reads lower without being any better.");
                    view.Text(["block"], "The shift lead is an AI with an AI voice. It only puts into words what code found. Before a sentence is said, code checks it against the finding: every figure with its unit and what it is a figure of, every line and sensor, every word that says a reading moved or a line stopped, and that it gives no instruction. The AI writes a sentence that fails once more. If the second one fails too, the plain sentence that code made is said instead. What can be done is the buttons on the wall, and stopping a line always asks a person to confirm.");
                    view.Text(["block"], "What you ask goes as text to an AI model from Anthropic that runs at Amazon, in the EU or else in the United States. Amazon keeps none of it and trains no AI on it. OpenAI checks your name, your question and every sentence an AI writes for others before anybody sees or hears it, and keeps nothing. The voice is from Microsoft, which keeps none of it. When you hold the button to ask, your voice goes to Deepgram, which keeps neither the sound nor the words. Nobody else hears your voice, and your questions and their answers stay on your page.");
                    view.Text(["block"], "The app keeps your plant (which shift it is in, what was pressed in it, its last handover note, a recording if you uploaded one) and the name you gave, until you delete them or 90 days pass without a visit. If you have not signed in, the plant belongs to this browser: it is gone when the browser forgets this site, or after 90 days without a visit. The app also keeps how much you used today and yesterday, even after you delete your data. Questions are not kept.");
                    view.Text(["block"], "Fonts: Barlow and Barlow Condensed by Jeremy Tribby, JetBrains Mono by JetBrains, SIL Open Font License.");
                });
                DeleteMyData(view);
            }));
}
