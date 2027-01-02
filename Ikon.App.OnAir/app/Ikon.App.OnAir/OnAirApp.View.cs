public partial class OnAirApp
{
    private const string Label = "font-mono text-[10px] font-medium uppercase tracking-[0.16em] text-muted-foreground";
    private const string Quiet = "h-9 rounded-md px-3 text-[13px] font-medium text-muted-foreground hover:bg-muted hover:text-foreground";
    private const string Solid = "h-10 rounded-md bg-brand-solid px-4 text-sm font-semibold text-primary-foreground hover:bg-brand-solid";
    private const string Outline = "h-10 rounded-md border border-border bg-transparent px-4 text-sm font-semibold text-foreground hover:bg-muted";
    private const string Segment = "h-9 flex-1 whitespace-nowrap rounded-md bg-transparent px-2 text-sm font-medium text-muted-foreground hover:bg-muted hover:text-foreground data-[state=on]:bg-foreground data-[state=on]:text-background";
    private const string Field = "border-border bg-muted focus-visible:border-muted-foreground focus-visible:ring-1 focus-visible:ring-muted-foreground";

    private static readonly ClientAudioCaptureOptions Microphone = new() { AutoGainControl = true, EchoCancellation = true, NoiseSuppression = true };

    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isInviting = new(false);

    /// <summary>What one page may do. It is worked out for the person whose page is drawn, and no page gets anybody else's.</summary>
    private readonly record struct Me(bool IsHost, bool MayBreakIn, int Listeners, IReadOnlyList<Audience.Listener> List);

    private Me Mine(string userId)
    {
        // Reading it makes the page draw again when somebody arrives or is invited
        _ = _audienceChanged.Value;

        lock (_gate)
        {
            var isHost = userId.Length > 0 && userId == _owner;
            return new Me(isHost, _audience.WhyNotBreakIn(userId, _owner) == null, _audience.Here(_owner), isHost ? [.. _audience.Listeners.Where(l => l.UserId != _owner && l.Pages > 0)] : []);
        }
    }

    private static string Clock(double seconds)
    {
        var whole = (int)Math.Max(0, Math.Round(seconds));
        return $"{(whole / 60).ToString(CultureInfo.InvariantCulture)}:{(whole % 60).ToString("00", CultureInfo.InvariantCulture)}";
    }

    private void Render(UIView view)
    {
        if (app.Clients[ReactiveScope.ClientId] is not { } client)
        {
            return;
        }

        var show = _show.Value;
        var me = Mine(client.UserId);
        var hears = _isListeningIn.Value;

        view.Column(["h-dvh w-full gap-0 overflow-hidden bg-background text-foreground"], content: view =>
        {
            Header(view, show, me, hears);

            // A dialog covers the page, so while one is open it shows what went wrong itself
            if (_problem.Value is { } problem && !_isNew.Value && !_isInviting.Value && !_isAbout.Value)
            {
                view.Box(["shrink-0 px-4 pb-2 lg:px-6"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Warning, onDismiss: async () => _problem.Value = null));
            }

            if (Room.Length == 0 || show.Stage is Stage.Opening or Stage.Gone or Stage.Unreachable or Stage.Idle)
            {
                Door(view, show);
            }
            else
            {
                view.Box(["flex min-h-0 w-full flex-1 flex-col lg:flex-row"], key: "studio", content: view =>
                {
                    view.Column(["hidden w-[272px] shrink-0 gap-0 border-r border-border lg:flex"], key: "order", content: view => Order(view, show));

                    view.Column(["min-h-0 min-w-0 flex-1 gap-0"], key: "air", content: view =>
                    {
                        view.Box(["h-[132px] w-full shrink-0 border-b border-border lg:h-[196px]"], key: "desk", content: view =>
                            view.Desk(show.Stage == Stage.OnAir, show.Speaker, show.IsSpeaking, show.IsListening, hears));

                        if (!hears && show.Stage == Stage.OnAir)
                        {
                            // A browser plays nothing until its person has pressed something
                            view.Row(["shrink-0 items-center gap-3 border-b border-border bg-muted px-4 py-2.5 lg:px-8"], key: "listen", content: view =>
                            {
                                view.Button([Button.PrimarySm, Solid, "h-9 gap-2"], key: "listen-button", onClick: () => ListenInAsync(true), content: view =>
                                {
                                    view.Icon(["size-4"], name: "volume-2");
                                    view.Text(text: "Listen");
                                });
                                view.Text(["text-[13px] text-muted-foreground"], "The hosts are talking. The sound is off on this page.");
                            });
                        }

                        view.Box(["shrink-0 lg:hidden"], key: "strip", content: view => Strip(view, show));
                        view.Box(["h-[136px] w-full shrink-0 border-b border-border lg:hidden"], key: "sheet-small", content: view => Sheet(view, show));
                        Middle(view, show, me);
                    });

                    view.Box(["hidden w-[400px] shrink-0 border-l border-border lg:block xl:w-[440px]"], key: "sheet", content: view => Sheet(view, show));
                });

                // The bar stays through every stage, so a button that is held is never taken away from under the thumb
                Composer(view, show, me);
            }

            NewDialog(view);
            InviteDialog(view, me);
            AboutDialog(view);
        });
    }

    private void Header(UIView view, ShowView show, Me me, bool hears) =>
        view.Row(["h-14 w-full shrink-0 items-center justify-between gap-3 border-b border-border px-4 lg:px-6"], key: "header", content: view =>
        {
            view.Row(["min-w-0 items-center gap-3"], content: view =>
            {
                view.Text(["shrink-0 font-heading text-[15px] font-bold uppercase tracking-[0.22em] text-foreground"], "On Air");

                if (show.Stage is Stage.OnAir or Stage.Ready or Stage.Ended)
                {
                    view.Text(["hidden truncate text-sm text-muted-foreground md:block"], show.Title);

                    if (show.Site.Length > 0)
                    {
                        // The site's name was read from the link's own address and passed the safety check with the document
                        view.Text([Label, "hidden shrink-0 normal-case tracking-normal lg:block"], show.Site);
                    }

                    if (show.IsSample)
                    {
                        view.Text([Label, "hidden shrink-0 rounded border border-border px-1.5 py-0.5 md:block"], "Sample");
                    }
                }
            });

            view.Row([Layout.Row.Actions, "shrink-0 items-center gap-1"], content: view =>
            {
                if (Room.Length > 0 && show.Stage is Stage.OnAir or Stage.Ready or Stage.Ended or Stage.Making)
                {
                    if (me.IsHost)
                    {
                        if (show.HasOwn && show.Stage is Stage.OnAir or Stage.Ended)
                        {
                            // The sample, or what a failed attempt left, is in the studio: the host's own programme is one press away
                            view.Button([Button.GhostSm, Quiet], "Your programme", key: "own-programme", onClick: LoadOwnAsync);
                        }

                        view.Button([Button.GhostSm, Quiet], "New", key: "new", disabled: show.Stage == Stage.Making, onClick: async () => _isNew.Value = true);
                        view.Button([Button.GhostSm, Quiet], me.Listeners > 0 ? $"Invite · {me.Listeners.ToString(CultureInfo.InvariantCulture)}" : "Invite", key: "invite", onClick: async () => _isInviting.Value = true);
                    }

                    if (hears)
                    {
                        view.Button([Button.GhostSm, Quiet], "Mute", key: "sound", onClick: () => ListenInAsync(false));
                    }
                }

                view.Button([Button.GhostSm, Quiet], "About", key: "about", onClick: async () => _isAbout.Value = true);
            });
        });

    /// <summary>What a page shows while there is no studio to show.</summary>
    private void Door(UIView view, ShowView show) =>
        view.Column(["min-h-0 flex-1 items-center justify-center gap-4 px-6 text-center"], key: "door", content: view =>
        {
            if (Room.Length == 0 && _isDoorShut.Value)
            {
                view.Text(["font-heading text-3xl font-semibold tracking-tight"], "Your studio can't be opened right now");
                view.Button([Button.PrimaryMd, Solid], "Try again", key: "again", onClick: TryTheDoorAgainAsync);
            }
            else if (Room.Length == 0 && _ownStudio.Value is { Length: > 0 } own)
            {
                view.Text(["font-heading text-2xl font-semibold tracking-tight text-muted-foreground"], "Opening your studio");
                view.Door(own, "Open your studio", opensByItself: true);
            }
            else if (show.Stage == Stage.Gone && Room.Length > 0)
            {
                view.Text(["font-heading text-3xl font-semibold tracking-tight"], "This studio is closed");
                view.Text(["max-w-sm text-base text-muted-foreground"], "This link doesn't open a studio. The studio may have been deleted by its host or not opened for 90 days, or the link may be incomplete.");
                view.Door("", "Open your own studio", opensByItself: false);
            }
            else if (show.Stage == Stage.Unreachable)
            {
                view.Text(["font-heading text-3xl font-semibold tracking-tight"], "The studio can't be opened right now");
                view.Text(["max-w-sm text-base text-muted-foreground"], "Reload the page in a moment.");
            }
            else
            {
                view.Text(["font-heading text-2xl font-semibold tracking-tight text-muted-foreground"], "Opening the studio");
            }
        });

    /// <summary>What went wrong for this page, inside a dialog that is open and covers the place where the page shows it.</summary>
    private void ProblemIn(UIView view, string key)
    {
        if (_problem.Value is { } problem)
        {
            view.Alert(problem, tone: SemanticTone.Warning, key: key, onDismiss: async () => _problem.Value = null);
        }
    }

    /// <summary>The running order: every segment with its time budget, and how far the one on the air has got.</summary>
    private void Order(UIView view, ShowView show)
    {
        view.Row(["h-11 shrink-0 items-center justify-between px-5"], content: view =>
        {
            view.Text([Label], "Running order");
            view.Text([Label], Clock(show.Order.Sum(s => s.Seconds)));
        });

        view.Box(["min-h-0 flex-1"], content: view => view.ScrollArea(rootStyle: ["h-full w-full"], content: view =>
            view.Column(["gap-0 pb-4"], content: view =>
            {
                for (var i = 0; i < show.Order.Count; i++)
                {
                    var (segment, index) = (show.Order[i], i);
                    var isOn = show.Stage == Stage.OnAir && index == show.Segment;
                    var isDone = show.Stage == Stage.Ended || show.Stage == Stage.OnAir && index < show.Segment;

                    view.Column([$"gap-1.5 border-t border-border px-5 py-3 {(isOn ? "bg-muted" : "")}"], key: $"segment-{index}", content: view =>
                    {
                        view.Row(["items-baseline justify-between gap-3"], content: view =>
                        {
                            view.Row(["min-w-0 items-baseline gap-2.5"], content: view =>
                            {
                                view.Text([$"font-mono text-[11px] {(isOn ? "text-brand-secondary" : "text-muted-foreground")}"], (index + 1).ToString("00", CultureInfo.InvariantCulture));
                                view.Text([$"text-sm font-medium leading-snug {(isDone ? "text-muted-foreground" : "text-foreground")}"], segment.Title);
                            });
                            view.Text(["shrink-0 font-mono text-[11px] text-muted-foreground"], isOn ? $"{Clock(show.Spent)} / {Clock(segment.Seconds)}" : Clock(segment.Seconds));
                        });

                        if (isOn)
                        {
                            view.Progress(["default", "h-[3px] w-full"], value: Math.Min(segment.Seconds, show.Spent), max: segment.Seconds, ariaLabel: "How far this segment has got");
                        }

                        view.Text(["pl-[26px] font-mono text-[10px] text-muted-foreground"], $"Passage{(segment.Passages.Count == 1 ? "" : "s")} {string.Join(", ", segment.Passages.Select(n => n.ToString(CultureInfo.InvariantCulture)))}");
                    });
                }
            })));

        if (!show.IsSample && show.Turns > 0)
        {
            view.Column(["shrink-0 gap-1 border-t border-border px-5 py-3"], key: "checked", content: view =>
            {
                view.Text([Label], "Checked against the document");
                view.Text(["font-mono text-[11px] text-muted-foreground"],
                    $"{show.Turns.ToString(CultureInfo.InvariantCulture)} turns · {show.Rewritten.ToString(CultureInfo.InvariantCulture)} rewritten · {show.Replaced.ToString(CultureInfo.InvariantCulture)} read out");
            });
        }
    }

    /// <summary>On a narrow page: the segment that is on, in one line.</summary>
    private static void Strip(UIView view, ShowView show)
    {
        if (show.Order.Count == 0)
        {
            return;
        }

        var index = Math.Clamp(show.Segment, 0, show.Order.Count - 1);
        var segment = show.Order[index];
        view.Row(["h-9 items-center justify-between gap-3 border-b border-border px-4"], content: view =>
        {
            view.Row(["min-w-0 items-baseline gap-2"], content: view =>
            {
                view.Text(["font-mono text-[11px] text-brand-secondary"], $"{(index + 1).ToString(CultureInfo.InvariantCulture)}/{show.Order.Count.ToString(CultureInfo.InvariantCulture)}");
                view.Text(["truncate text-[13px] font-medium"], segment.Title);
            });
            view.Text(["shrink-0 font-mono text-[11px] text-muted-foreground"], show.Stage == Stage.OnAir ? $"{Clock(show.Spent)} / {Clock(segment.Seconds)}" : Clock(segment.Seconds));
        });
    }

    private static void Sheet(UIView view, ShowView show)
    {
        var inSegment = show.Order.Count == 0 ? [] : show.Order[Math.Clamp(show.Segment, 0, show.Order.Count - 1)].Passages;
        view.Paper(show.Title, show.Site, show.Passages, show.Stage is Stage.OnAir ? show.Lit : 0, inSegment, show.IsCut);
    }

    /// <summary>The middle of the studio: the line that is being said and the transcript, or what the studio waits for.</summary>
    private void Middle(UIView view, ShowView show, Me me)
    {
        if (show.Stage == Stage.Making)
        {
            view.Column(["min-h-0 flex-1 items-center justify-center gap-3 px-6 text-center"], key: "making", content: view =>
            {
                view.Text([Label], "Making your programme");
                view.Text(["font-heading text-2xl font-semibold tracking-tight lg:text-3xl"], show.Step);
            });
            return;
        }

        view.Box(["min-h-0 flex-1"], key: "middle", content: view => view.ScrollArea(rootStyle: ["h-full w-full"], content: view =>
            view.Column(["gap-5 px-4 pb-6 pt-4 lg:px-8 lg:pt-6"], content: view =>
            {
                if (show.Notice is { } notice)
                {
                    view.Box(["border-l-2 border-brand py-1 pl-4"], key: "notice", content: view => view.Text(["text-base leading-snug"], notice));
                }

                if (show.IsNotKept)
                {
                    view.Text(["text-sm text-muted-foreground"], "This programme couldn't be saved, so it is only here until the studio closes.");
                }

                switch (show.Stage)
                {
                    case Stage.Ready:
                        view.Column(["gap-3"], key: "ready", content: view =>
                        {
                            view.Text([Label], $"{Clock(show.Order.Sum(s => s.Seconds))} · {(show.Tone == Tone.Briefing ? "briefing" : "explainer")}");
                            view.Text(["font-heading text-2xl font-semibold leading-tight tracking-tight lg:text-4xl"], show.Title);

                            if (me.IsHost)
                            {
                                view.Row(["flex-wrap gap-2 pt-1"], content: view =>
                                {
                                    view.Button([Button.PrimaryMd, Solid], "Go on air", key: "play", onClick: () => PlayAsync(isSample: false));
                                    view.Button([Button.OutlineMd, Outline], "Hear the sample", key: "sample", onClick: () => PlayAsync(isSample: true));
                                });
                            }
                            else
                            {
                                view.Text(["text-base text-muted-foreground"], "The host hasn't started the programme yet.");
                            }
                        });
                        break;
                    case Stage.Ended:
                        view.Column(["gap-3"], key: "ended", content: view =>
                        {
                            view.Text([Label], "Off air");
                            view.Text(["font-heading text-2xl font-semibold leading-tight tracking-tight lg:text-4xl"], "That's the programme");

                            if (me.IsHost)
                            {
                                view.Row(["flex-wrap gap-2 pt-1"], content: view =>
                                {
                                    view.Button([Button.PrimaryMd, Solid], "New programme", key: "new-here", onClick: async () => _isNew.Value = true);
                                    view.Button([Button.OutlineMd, Outline], "Play it again", key: "again", onClick: () => PlayAsync(show.IsSample));
                                });
                            }
                        });
                        break;
                }

                Transcript(view, show, me);
            })));
    }

    private void Transcript(UIView view, ShowView show, Me me)
    {
        if (show.Lines.Count == 0)
        {
            return;
        }

        var now = show.Stage == Stage.OnAir ? show.Lines[^1] : null;

        if (now != null)
        {
            view.Column(["gap-2"], key: $"now-{now.Id}", content: view =>
            {
                Byline(view, now, isNow: true, show.IsSpeaking);
                view.Text([$"font-heading text-[22px] font-medium leading-[1.3] tracking-tight lg:text-[30px] lg:leading-[1.25] {(now.IsCut ? "text-muted-foreground" : "text-foreground")}"], now.Words);
            });

            if (me.IsHost && show.Lines.Count > 1)
            {
                view.Row(["items-center justify-between gap-3 border-t border-border pt-3"], key: "earlier-head", content: view =>
                {
                    view.Text([Label], "Earlier");
                    view.Button([Button.GhostSm, Quiet, "h-7 px-2 text-xs"], "Stop", key: "stop", ariaLabel: "Stop the programme", onClick: StopAsync);
                });
            }
            else if (show.Lines.Count > 1)
            {
                view.Text([Label, "border-t border-border pt-3"], "Earlier");
            }
        }

        view.Column(["gap-3.5"], key: "earlier", content: view =>
        {
            // Newest first, so the line that was just said is next to the one that is being said
            foreach (var line in show.Lines.Reverse().Skip(now == null ? 0 : 1).Take(40))
            {
                view.Column(["gap-1"], key: $"line-{line.Id}", content: view =>
                {
                    Byline(view, line, isNow: false, false);
                    view.Text(["text-[15px] leading-relaxed text-muted-foreground"], line.Words);
                });
            }
        });
    }

    /// <summary>Who said a line, and what the checks did with it.</summary>
    private static void Byline(UIView view, LineView line, bool isNow, bool isSpeaking) =>
        view.Row(["flex-wrap items-center gap-x-2.5 gap-y-1"], content: view =>
        {
            var name = line.Who switch
            {
                "nora" => "Nora",
                "felix" => "Felix",
                "host" => "The host asks",
                _ => line.Listener > 0 ? $"Listener {line.Listener.ToString(CultureInfo.InvariantCulture)} asks" : "A listener asks",
            };

            if (isNow && isSpeaking)
            {
                view.Box([$"size-2 rounded-full bg-[{StudioNodes.ColourOf(line.Who)}]"]);
            }

            view.Text([$"font-mono text-[11px] font-medium uppercase tracking-[0.14em] text-[{StudioNodes.ColourOf(line.Who)}]"], name);

            var mark = line.IsCut ? "cut short" : line.Mark switch
            {
                "rewritten" => "rewritten after a check",
                "read" => "read from the document",
                "answer" => "answers",
                _ => "",
            };

            if (mark.Length > 0)
            {
                view.Text(["font-mono text-[10px] uppercase tracking-[0.12em] text-muted-foreground"], mark);
            }

            if (line.Passage > 0)
            {
                view.Text(["font-mono text-[10px] uppercase tracking-[0.12em] text-muted-foreground"], $"passage {line.Passage.ToString(CultureInfo.InvariantCulture)}");
            }
        });

    private void Composer(UIView view, ShowView show, Me me)
    {
        var whyNot = show.Stage != Stage.OnAir ? "The hosts are not on the air" : me.MayBreakIn ? null : "Only the host and invited listeners can break in";

        view.Column(["shrink-0 gap-1.5 border-t border-border px-4 pb-4 pt-3 lg:px-6 lg:pb-5"], key: "composer", content: view =>
        {
            view.Row(["items-center gap-2"], content: view =>
            {
                view.Box(["min-w-0 flex-1"], content: view =>
                    view.TextField(["default", Field, "h-12 w-full rounded-md px-4 text-base"], key: "ask", placeholder: whyNot ?? "Break in with a question", ariaLabel: "Your question to the hosts",
                        maxLength: Lines.LongestQuestion, bind: _ask, clearOnSubmit: false, disabled: whyNot != null, onSubmit: AskAsync));
                view.PushToTalkButton(["default", MicButton.States, "h-12 shrink-0 rounded-md bg-brand-solid px-4 text-sm font-semibold text-primary-foreground hover:bg-brand-solid disabled:opacity-40"],
                    key: "talk", text: "Hold to talk", permissionText: "Turn on the mic", permissionDeniedText: "Mic is blocked", holdReleaseDelayMs: 250, audioOptions: Microphone, disabled: whyNot != null);
            });

            if (whyNot != null && show.Stage == Stage.OnAir)
            {
                view.Text(["text-xs text-muted-foreground"], "Only the host and listeners the host invited can break in. Ask the host to invite you.");
            }
        });
    }

    private void NewDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[92dvh] max-w-xl overflow-y-auto rounded-xl"], title: "New programme", description: "Paste a document or give a link. Two AI hosts talk it through, and you can break in.",
            open: _isNew.Value, onOpenChange: async open => _isNew.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                ProblemIn(view, "problem-new");
                view.TextArea(["default", Field, "min-h-[150px] w-full rounded-md px-3 py-2 text-sm"], key: "text", placeholder: "Paste the document's text", ariaLabel: "The document's text",
                    rows: 7, maxLength: Sources.Longest, bind: _draftText);

                if (Sources.IsFull(_draftText.Value))
                {
                    view.Text(["text-xs leading-relaxed text-brand-secondary"], key: "full", text: "The hosts read 24,000 letters, and this text fills that. If your document is longer, what comes after is left out, and the page will say so.");
                }

                view.Row(["flex-wrap items-center gap-2"], content: view =>
                {
                    view.FileUpload([Button.OutlineSm, "h-9 gap-2 rounded-md px-3 text-[13px] font-medium"], accept: [".txt", ".md", ".markdown", ".text"], maxFileSize: LargestFile, key: "file",
                        onValidationError: async _ => _problem.Value = "Choose a plain text or Markdown file of at most 200 KB.",
                        onUploadStart: UploadStartAsync, onUploadComplete: UploadCompleteAsync, onUploadError: async _ => _problem.Value = "The file didn't arrive. Try again.",
                        content: view =>
                        {
                            view.Icon(["size-4"], name: "upload");
                            view.Text(text: "Upload a text file");
                        });
                    view.Box(["min-w-[200px] flex-1"], content: view =>
                        view.TextField(["default", Field, "h-9 w-full rounded-md px-3 text-sm"], key: "link", placeholder: "or a link to a public page", ariaLabel: "A link to a public page", maxLength: Sites.LongestLink, bind: _draftLink));
                });

                view.Row(["flex-wrap gap-3"], content: view =>
                {
                    view.Column(["min-w-[180px] flex-1 gap-1.5"], content: view =>
                    {
                        view.Text([Label], "Length");
                        view.ToggleGroupSingle(["flex w-full gap-1 rounded-lg border border-border p-1"], value: _draftMinutes.Value, ariaLabel: "Length", onValueChange: async v => _draftMinutes.Value = v.Length > 0 ? v : _draftMinutes.Value, content: view =>
                        {
                            foreach (var minutes in RunningOrder.Lengths)
                            {
                                var value = minutes.ToString(CultureInfo.InvariantCulture);
                                view.ToggleGroupItem([Segment], value: value, key: value, content: view => view.Text(text: $"{value} min"));
                            }
                        });
                    });
                    view.Column(["min-w-[180px] flex-1 gap-1.5"], content: view =>
                    {
                        view.Text([Label], "Tone");
                        view.ToggleGroupSingle(["flex w-full gap-1 rounded-lg border border-border p-1"], value: _draftTone.Value, ariaLabel: "Tone", onValueChange: async v => _draftTone.Value = v.Length > 0 ? v : _draftTone.Value, content: view =>
                        {
                            view.ToggleGroupItem([Segment], value: nameof(Tone.Briefing), key: "briefing", content: view => view.Text(text: "Briefing"));
                            view.ToggleGroupItem([Segment], value: nameof(Tone.Explainer), key: "explainer", content: view => view.Text(text: "Explainer"));
                        });
                    });
                });

                view.Text(["text-xs leading-relaxed text-muted-foreground"], "Only you and people you give the studio's link see the document. It is kept for 90 days after the studio was last opened, and it replaces the programme you made before. A link's page is read for you by a reading service, and nothing a page says is taken as an instruction.");
                view.Button([Button.PrimaryMd, Solid, "self-start"], "Go on air", key: "make", onClick: MakeFromDraftAsync);
            }));

    private void InviteDialog(UIView view, Me me) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto rounded-xl"], title: "Invite listeners", description: "Everybody with this link hears the programme as you do, and sees the document.",
            open: _isInviting.Value && me.IsHost, onOpenChange: async open => _isInviting.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                ProblemIn(view, "problem-invite");
                view.CopyField(app.JoinUrl(new { room = Room }), label: "The studio's link", copyLabel: "Copy");

                view.Column(["gap-0"], key: "listeners", content: view =>
                {
                    view.Text([Label, "pb-2"], "Who may break in");

                    if (me.List.Count == 0)
                    {
                        view.Text(["border-t border-border py-3 text-sm text-muted-foreground"], "Nobody else is listening yet. Listeners have no names: they are numbered as they arrive.");
                    }

                    foreach (var listener in me.List)
                    {
                        var number = listener.Number;
                        view.Row(["items-center justify-between gap-3 border-t border-border py-2.5"], key: $"listener-{number}", content: view =>
                        {
                            view.Text(["text-sm"], $"Listener {number.ToString(CultureInfo.InvariantCulture)}");
                            view.Switch(value: listener.IsInvited, ariaLabel: $"Listener {number.ToString(CultureInfo.InvariantCulture)} may break in", onValueChange: isInvited => InviteAsync(number, isInvited));
                        });
                    }
                });
            }));

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto rounded-xl"], title: "About On Air", description: "", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                ProblemIn(view, "problem-about");
                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "Nora and Felix are AI hosts with AI voices. They are not real people, and they imitate no presenter or programme. An AI proposes the running order and writes each turn. The app sets every time budget, and it checks each turn before it is said: its figures, names and dates must be in the passages of its segment. A turn that fails is written once more, and after that the host reads a sentence from the document instead. A figure is checked with its size, so 4.2 billion is not 4.2 million, but not with what it counts. Names and number words are checked in English only, and a name that is also an everyday word, such as Young, can pass at the start of a sentence.");
                    view.Text(["block"], "The hosts say what a document says. They are told to give no legal, medical or investment advice, and a question that asks what you should do gets a ready answer that says so.");
                    view.Text(["block"], "Your document and what you ask go as text to an AI model from Anthropic that runs at Amazon, in the EU or else in the United States. Amazon keeps none of it and trains no AI on it. OpenAI checks the document, every line an AI writes and every question before anybody else sees or hears it, and keeps nothing. The hosts speak with AI voices from Microsoft, which keeps none of their lines. When you hold the button, Deepgram turns your voice into words and keeps neither. Nobody hears your voice.");
                    view.Text(["block"], "A link's address goes to Spider, a service that reads the page for the app. It keeps a log of requests for 30 days and trains no AI on it.");
                    view.Text(["block"], "Your studio keeps the document and running order of your last programme until you delete them or nobody opens the studio for 90 days. The app also keeps how much you used today and yesterday, even after you delete your data. Questions are not kept.");
                    view.Text(["block"], "Fonts: Space Grotesk by Florian Karsten, Inter by Rasmus Andersson, JetBrains Mono by JetBrains, SIL Open Font License.");
                });
                view.AlertDialog(title: "Delete your data?", description: "Your studio, its document and its link are deleted for good. In other studios, your questions and the hosts' answers to them are removed from the page, and a question that still waits is not answered.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
