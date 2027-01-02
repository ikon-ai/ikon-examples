public partial class SnagApp
{
    private const string Round = "rounded-full";
    private const string Quiet = "rounded-full bg-muted text-foreground hover:bg-border";

    private static readonly (string Name, string Brief)[] Briefs =
    [
        ("New flat", "A new flat before the keys are handed over. Find everything the builder has to fix"),
        ("Safety round", "A safety round. Find everything that can hurt someone"),
        ("Moving out", "A home before someone moves out. Find all damage and wear"),
    ];

    // Where the faults are in the kitchen photo on the first page
    private static readonly (int Number, Grade Grade, string Where)[] Stickers =
        [(1, Grade.Repair, "left-[60%] top-[31%]"), (2, Grade.Cosmetic, "left-[73%] top-[50%]")];

    private readonly ClientReactive<string> _briefDraft = new("");
    private readonly ClientReactive<bool> _inviting = new(false);
    private readonly ClientReactive<bool> _deleting = new(false);
    private readonly Reactive<byte[]?> _cover = new(null);

    private const string AboutSeeing = "While you film, an AI gets a still from your camera every few seconds, and a speech recogniser hears what you say. The stills go to Google and the sound to Groq. Neither trains on them. Google may keep a still for up to 90 days when its abuse filter flags it.";
    private const string AboutKept = "Snag keeps the list and one close-up of each fault, cut to the fault. The rest of each picture, the video and the sound are not kept.";
    private const string AboutSharing = "A walk is yours alone until you share it. People with the link then get the list and the close-ups, see your camera while you film, and read what you and the AI say. Before they get anything, filters at OpenAI and Google check the words and the close-ups.";
    private const string AboutDeleting = "A walk that nobody opens for 90 days is deleted. You can delete a walk on its page, or all of them here.";

    private void Render(IView view) =>
        view.Column(["h-dvh w-full overflow-hidden bg-background font-sans text-foreground"], content: page =>
        {
            if (!InRoom)
            {
                RenderStart(page);
                return;
            }

            // The page has to be drawn again when a part, a check or a close-up changes. Those are not reactives, so the page reads this counter, which changes with them
            _ = _seats.Value;
            var part = PartOf(ReactiveScope.ClientId);

            if (_walk.Value is not { } whole || part == Part.Nobody)
            {
                page.Column(["m-auto max-w-sm items-center gap-5 p-6 text-center"], content: gone =>
                {
                    gone.Heading(["font-heading text-3xl font-semibold"], text: "Nothing to see here", level: 1);
                    gone.Text(["block text-lg text-muted-foreground"], text: "This walk is gone, or it isn't shared.");
                    gone.Button([Button.PrimaryLg, Round], text: "New walk", onClick: () => GoAsync(app.JoinUrl(new { })));
                });
                return;
            }

            // Others get only what a check has passed
            var walk = part >= Part.Helper ? whole : whole.ForOthers(Passed);

            if (_filming.Value is { } filming)
            {
                RenderLive(page, walk, filming, part);
            }
            else if (whole.Snags.Count > 0)
            {
                RenderReport(page, walk, part);
            }
            else
            {
                RenderReady(page, walk, part);
            }
        });

    private void RenderProblem(IView view)
    {
        if (_problem.Value is { } problem)
        {
            view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
        }

        if (_notSaved.Value)
        {
            view.Alert("Some changes were not saved.", tone: SemanticTone.Error);
        }
    }

    private static void Sticker(IView view, int number, Grade grade, string? where = null, string size = "size-8 text-sm") =>
        view.Box([$"flex shrink-0 items-center justify-center {Round} {size} font-heading font-bold", where == null ? "" : $"absolute -translate-x-1/2 -translate-y-1/2 {where} shadow-md",
            grade switch { Grade.Danger => "bg-brand-solid text-foreground ring-4 ring-brand/35", Grade.Repair => "bg-brand-solid text-foreground", _ => "bg-card text-foreground border-2 border-brand" }], content: dot => dot.Text(text: $"{number}"));

    private void RenderStart(IView page) =>
        page.Box(["min-h-0 flex-1 overflow-y-auto"], content: scroll => scroll.Column(["mx-auto min-h-full w-full max-w-6xl lg:flex-row lg:items-center lg:gap-16 lg:p-10"], content: split =>
        {
            split.Box(["relative h-[34dvh] w-full shrink-0 overflow-hidden lg:h-auto lg:w-[42%] lg:aspect-[3/4] lg:max-h-[calc(100dvh-5rem)] lg:rounded-3xl bg-muted"], content: cover =>
            {
                if (_cover.Value is { } picture)
                {
                    // The frame and the photo have different shapes, so the stickers sit on the photo and move with it
                    cover.Box(["absolute left-0 top-1/2 w-full -translate-y-[36%] aspect-[2/3] lg:-translate-y-1/2"], content: photo =>
                    {
                        photo.Image(["size-full object-cover"], data: picture, mimeType: "image/jpeg", alt: "A new kitchen with two faults marked");

                        foreach (var (number, grade, where) in Stickers)
                        {
                            Sticker(photo, number, grade, where);
                        }
                    });
                }
            });
            split.Column(["min-w-0 flex-1 gap-6 p-5 lg:p-0"], content: words =>
            {
                words.Column(["gap-3"], content: top =>
                {
                    top.Button([Button.GhostMd, "size-11 rounded-full p-0 self-end -mb-8 lg:-mb-4"], icon: "info", ariaLabel: "About Snag", onClick: async () => _isAbout.Value = true);
                    top.Heading(["font-heading text-4xl lg:text-6xl font-semibold tracking-tight leading-[1.02]"], text: "Film the place. The list writes itself.", level: 1);
                    top.Text(["block text-lg text-muted-foreground"], text: "Walk around with your phone. An AI sees and hears what is wrong.");
                });
                RenderProblem(words);
                words.Text(["block font-semibold -mb-3"], text: "What are you checking?");
                words.Row(["flex-wrap gap-2"], content: row =>
                {
                    foreach (var (name, brief) in Briefs)
                    {
                        row.Button([Button.SecondaryLg, Quiet], key: name, text: name, onClick: () => StartAsync(brief));
                    }
                });
                words.Row([Layout.Row.Form], content: row =>
                {
                    row.TextField(["default", "min-w-0 flex-1"], bind: _briefDraft, placeholder: "Something else", ariaLabel: "What you are checking", onSubmit: async _ => await StartAsync(_briefDraft.Value));
                    row.Button([Button.PrimaryMd, Round, "shrink-0"], text: "Start", disabled: string.IsNullOrWhiteSpace(_briefDraft.Value), disabledReason: "Say what you are checking", onClick: () => StartAsync(_briefDraft.Value));
                });
                words.Button([Button.GhostMd, Round, "self-start -ml-3 gap-2"], text: "Walk through a sample flat", onClick: () => StartAsync(Briefs[0].Brief, isSample: true), content: button =>
                {
                    button.Icon(["size-5"], name: "footprints");
                    button.Text(text: "Walk through a sample flat");
                });
                RenderEarlier(words);
            });
            RenderAbout(split);
        }));

    private void RenderAbout(IView page)
    {
        page.Dialog(["default"], open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, title: "About Snag", contentStyle: ["default", "max-w-lg"], contentSlot: dialog => dialog.Column(["gap-3"], content: body =>
        {
            foreach (var line in new[] { AboutSeeing, AboutKept, AboutSharing, AboutDeleting })
            {
                body.Text(["block text-muted-foreground"], text: line);
            }

            body.Button([Button.OutlineErrorSm, Round, "self-start mt-2"], text: "Delete my data", onClick: async () => (_isAbout.Value, _isForgetting.Value) = (false, true));
        }));
        page.Dialog(["default"], open: _isForgetting.Value, onOpenChange: async open => _isForgetting.Value = open, title: "Delete all your walks?", contentStyle: ["default", "max-w-sm"], contentSlot: dialog => dialog.Column(["gap-4"], content: body =>
        {
            body.Text(["block text-muted-foreground"], text: "Every walk you began is deleted, with its list and close-ups. Their links stop working.");
            body.Row(["flex-wrap gap-2"], content: row =>
            {
                row.Button([Button.OutlineErrorSm, Round], text: "Delete everything", onClick: ForgetMeAsync);
                row.Button([Button.GhostSm, Round], text: "Keep them", onClick: async () => _isForgetting.Value = false);
            });
        }));
    }

    private void RenderEarlier(IView view)
    {
        if (_earlier.Value.Count == 0)
        {
            return;
        }

        view.Column(["gap-1 border-t border-border pt-4"], content: list =>
        {
            foreach (var walk in _earlier.Value)
            {
                list.Link(["flex items-center gap-3 rounded-xl px-2 py-2 -mx-2 text-foreground no-underline hover:bg-muted"], key: walk.Room, href: app.JoinUrl(new { room = walk.Room }), rel: "external", content: row =>
                {
                    row.Text(["min-w-0 flex-1 truncate"], text: Short(walk.Brief));
                    row.Text(["shrink-0 text-sm text-muted-foreground"], text: $"{walk.Snags} found");
                    row.Text(["shrink-0 text-sm text-muted-foreground"], text: $"{walk.At:d MMM}");
                });
            }
        });
    }

    private static string Short(string brief) => brief.Length == 0 ? "A walk" : Briefs.FirstOrDefault(b => b.Brief == brief).Name ?? brief;

    private void RenderReady(IView page, Walk walk, Part part) =>
        page.Column(["min-h-0 flex-1 overflow-y-auto p-5 lg:p-10"], content: scroll => scroll.Column(["mx-auto my-auto w-full max-w-md items-center gap-6 text-center"], content: ready =>
        {
            ready.Heading(["font-heading text-4xl font-semibold tracking-tight"], text: Short(walk.Brief), level: 1);
            ready.Column(["w-full text-left"], content: RenderProblem);

            if (part < Part.Helper)
            {
                ready.Text(["block text-lg text-muted-foreground"], text: "Waiting for the camera");
                return;
            }

            ready.Text(["block text-lg text-muted-foreground"], text: "Point the camera at things and say what you notice.");
            ready.Button([Button.PrimaryLg, Round, "w-full"], text: "Start filming", onClick: FilmHereAsync);
            ready.Column(["gap-2 text-left text-sm text-muted-foreground"], content: notice =>
            {
                notice.Text(["block"], text: "An AI at Google gets a still every few seconds, and a recogniser at Groq hears what you say. Neither trains on them.");
                notice.Text(["block"], text: "One close-up of each fault is kept. The rest of the picture, the video and the sound are not.");
                notice.Text(["block", _isShared.Value ? "font-semibold text-foreground" : ""], text: _isShared.Value
                    ? "This walk is shared. People with the link see the camera live and read what is said."
                    : "Nobody else sees anything until you share the walk.");
            });

            if (part == Part.Owner && _owner is { } owner)
            {
                ready.Box(["hidden lg:block"], content: phone => phone.Column(["items-center gap-3 pt-4"], content: with =>
                {
                    with.Box(["rounded-2xl bg-white p-3"], content: b => b.QR(["size-40"], value: app.JoinUrl(new { room = Room, film = owner.Key }), size: 160, alt: "Film with your phone"));
                    with.Text(["block text-muted-foreground"], text: "Or film with your phone. The code works once.");
                }));
                ready.Row(["flex-wrap items-center justify-center gap-2"], content: RenderDelete);
            }
        }));

    private void RenderLive(IView page, Walk walk, Filming filming, Part part)
    {
        var films = filming.ClientSessionId == ReactiveScope.ClientId;
        var isOwn = part >= Part.Helper;
        page.Column(["min-h-0 flex-1 landscape:flex-row"], content: split =>
        {
            split.Column(["relative min-h-0 min-w-0 flex-[6] items-center justify-center overflow-hidden bg-foreground landscape:flex-[5] [container-type:size]"], content: stage => RenderPicture(stage, walk, filming, films, isOwn));
            split.Column(["min-h-0 min-w-0 flex-[5] gap-3 p-4 landscape:flex-[4] lg:max-w-xl lg:p-6"], content: side =>
            {
                side.Row(["shrink-0 items-center justify-between gap-3"], content: top =>
                {
                    top.Column(["min-w-0"], content: names =>
                    {
                        names.Heading(["truncate font-heading text-2xl font-semibold tracking-tight"], text: isOwn && _place.Value.Length > 0 ? _place.Value : Short(walk.Brief), level: 1);
                        names.Text(["block text-sm text-muted-foreground"], text: _isBlind.Value ? "The AI isn't answering" : walk.IsFull ? "The list is full" : $"{walk.Listed.Count()} found");
                    });
                    top.Row(["shrink-0 gap-2"], content: buttons =>
                    {
                        if (isOwn)
                        {
                            buttons.Button([Button.SecondaryMd, Quiet], text: _isShared.Value ? "Sharing" : "Invite", onClick: async () => _inviting.Value = true);
                            buttons.Button([Button.PrimaryMd, Round], text: "End", onClick: async () =>
                            {
                                Require(Part.Helper);
                                await EndAsync(filming);
                            });
                        }
                    });
                });
                RenderProblem(side);
                RenderUnchecked(side, walk, isOwn);
                side.Column(["min-h-0 flex-1 gap-2 overflow-y-auto"], key: "list", content: list =>
                {
                    foreach (var snag in walk.Listed.Reverse())
                    {
                        RenderRow(list, snag, isOwn);
                    }

                    if (!walk.Listed.Any())
                    {
                        list.Text(["m-auto text-center text-muted-foreground"], text: "Nothing found yet");
                    }
                });
                side.Composer(["default", "shrink-0"], key: "write", placeholder: films ? "Write what you see" : "Write to the person filming", ariaLabel: films ? "Write what you see" : "Write to the person filming", maxRows: 3,
                    onSubmit: WriteAsync);
            });
        });

        if (isOwn)
        {
            RenderInvite(page, "Let someone watch", "People with the link see your camera live, get the list and its close-ups, and read what you and the AI say.", "Let people watch");
        }
    }

    /// <summary>The owner decides here whether anybody else gets anything of the walk, and can take it back.</summary>
    private void RenderInvite(IView page, string title, string what, string share)
    {
        var link = app.JoinUrl(new { room = Room });
        page.Dialog(["default"], open: _inviting.Value, onOpenChange: async open => _inviting.Value = open, title: title, contentStyle: ["default", "max-w-sm"], contentSlot: dialog => dialog.Column(["items-center gap-4"], content: body =>
        {
            body.Text(["block w-full text-muted-foreground"], text: what);

            if (!_isShared.Value)
            {
                body.Text(["block w-full font-semibold"], text: "Nobody but you can open this walk now.");
                body.Button([Button.PrimaryMd, Round, "self-start"], text: share, onClick: () => ShareAsync(true));
                return;
            }

            body.Box(["rounded-2xl bg-white p-3"], content: b => b.QR(["size-44"], value: link, size: 176, alt: "Open this walk"));
            body.CopyField(link, clamp: true, style: ["default", "w-full min-w-0"]);
            body.Row(["w-full flex-wrap items-center justify-between gap-2"], content: row =>
            {
                row.Text(["text-sm text-muted-foreground"], text: Watching());
                row.Button([Button.OutlineErrorSm, Round], text: "Stop sharing", onClick: () => ShareAsync(false));
            });
        }));
    }

    private string Watching() => Watchers switch { 0 => "Nobody is watching", var some => $"{some} watching" };

    private void RenderPicture(IView stage, Walk walk, Filming filming, bool films, bool isOwn)
    {
        var (width, height) = _frame.Value;
        var aspect = FormattableString.Invariant($"{(double)width / height:0.####}");
        stage.Box([$"relative w-[min(100cqw,calc(100cqh*{aspect}))] aspect-[{width}/{height}]"], key: "frame", content: frame =>
        {
            if (filming.IsSample)
            {
                if (_samplePicture.Value is { } sample)
                {
                    frame.Image(["size-full motion-[0:opacity-0_scale-105,100:opacity-100_scale-100] motion-duration-700ms"], key: $"sample-{sample.Data.Length}", data: sample.Data, mimeType: "image/jpeg", alt: "The sample flat");

                    foreach (var snag in walk.Listed)
                    {
                        if (_seenOnSample.TryGetValue(snag.Number, out var seen) && seen.Photo == sample.Data)
                        {
                            Sticker(frame, snag.Number, snag.Grade, Percent(seen.Mark.X / 10, seen.Mark.Y / 10));
                        }
                    }
                }
            }
            else
            {
                frame.VideoSurface(["size-full"], surface: Surface, localPreviewStreamId: _cameraId.Value, placeholder: wait => wait.Column(["size-full items-center justify-center"], content: c => c.Spinner()),
                    onTap: films ? null : async tap => PointAt(tap.X, tap.Y), key: "camera");
            }

            if (_spot.Value is { } spot)
            {
                frame.Box([$"pointer-events-none absolute size-16 -translate-x-1/2 -translate-y-1/2 {Round} border-4 border-brand animate-pulse {Percent(spot.X * 100, spot.Y * 100)}"], key: $"spot-{spot.Beat}");
            }
        });

        if (_word.Value is { } word)
        {
            stage.Box(["pointer-events-none absolute inset-x-3 bottom-3 flex justify-center"], key: $"word-{word.Beat}", content: line =>
                line.Text([$"max-w-md rounded-2xl px-4 py-2 text-base leading-snug {(word.IsFromWatcher ? "bg-brand-solid text-foreground font-semibold" : "bg-card text-foreground")}"], text: word.Text));
        }

        stage.Row(["absolute left-3 top-3 items-center gap-2 rounded-full bg-foreground/70 px-3 py-1.5 text-sm text-background"], key: "state", content: state =>
        {
            state.Box([$"size-2 {Round} bg-brand-solid {(_isLooking.Value ? "animate-pulse" : "")}"]);
            state.Text(text: filming.IsSample ? "Sample flat" : _hears.Value ? "The AI sees and hears" : "The AI sees");
        });

        if (isOwn)
        {
            // The person filming has to know at every moment whether somebody sees their home
            stage.Row([$"absolute right-3 top-3 items-center rounded-full px-3 py-1.5 text-sm {(_isShared.Value ? "bg-brand-solid text-foreground font-semibold" : "bg-foreground/70 text-background")}"], key: "watching", content: state =>
                state.Text(text: _isShared.Value ? Watching() : "Only you"));
        }
    }

    private static string Percent(double x, double y) => FormattableString.Invariant($"left-[{x:0.##}%] top-[{y:0.##}%]");

    private void RenderRow(IView list, Snag snag, bool isOwn) =>
        list.Row(["shrink-0 items-center gap-3 rounded-2xl bg-card p-2 pr-4 motion-[0:opacity-0_-translate-y-[10px],100:opacity-100_translate-y-0] motion-duration-300ms"], key: $"snag-{snag.Number}", content: row =>
        {
            RenderCloseup(row, snag, "w-20 lg:w-24 shrink-0 rounded-xl", isMarked: false);
            row.Column(["min-w-0 flex-1"], content: words =>
            {
                words.Text(["block font-semibold leading-snug"], text: snag.What);
                words.Text(["block text-sm text-muted-foreground"], text: Under(snag));
                RenderOnlyYou(words, snag, isOwn);
            });
            Sticker(row, snag.Number, snag.Grade);
        });

    private void RenderOnlyYou(IView view, Snag snag, bool isOwn)
    {
        if (!isOwn || !_isShared.Value || Passed(snag.Text))
        {
            return;
        }

        if (Refused(snag.Text))
        {
            view.Text(["block text-sm font-semibold"], text: "Only you see this");
        }
        else if (_unchecked != Unchecked.Nothing)
        {
            // While a check runs, the line would only flash. It is there when the check could not be done.
            view.Text(["block text-sm font-semibold"], text: "Not checked yet, so only you see this");
        }
    }

    /// <summary>Tells the owner of a shared walk that others don't get some of its texts yet, and why.</summary>
    private void RenderUnchecked(IView view, Walk whole, bool isOwn)
    {
        if (isOwn && _isShared.Value && Checks.Telling(_unchecked, whole.Texts().Count(t => !Passed(t) && !Refused(t))) is { } telling)
        {
            view.Text(["block text-sm font-semibold"], key: "unchecked", text: telling);
        }
    }

    private static string Under(Snag snag) => string.Join(", ", new[] { snag.Grade == Grade.Danger ? "Dangerous" : "", snag.Trade }.Where(t => t.Length > 0));

    private void RenderCloseup(IView view, Snag snag, string style, bool isMarked = true)
    {
        if (_shots.GetValueOrDefault(snag.Number) is not { } shot)
        {
            return;
        }

        // The picture is the close-up itself, as everybody with the link gets it. Nothing more of it exists.
        view.Box([$"relative aspect-[4/3] overflow-hidden bg-muted {style}"], content: frame =>
        {
            frame.Image(["absolute inset-0 size-full object-cover"], data: shot.Data, mimeType: "image/jpeg", alt: snag.What);

            if (isMarked && snag.Mark is { } mark)
            {
                var (left, top, right, bottom) = (mark.Left / 10.0, mark.Top / 10.0, mark.Right / 10.0, mark.Bottom / 10.0);
                frame.Box([FormattableString.Invariant($"absolute rounded-xl border-[3px] border-brand left-[{left - 2:0.##}%] top-[{top - 2:0.##}%] w-[{right - left + 4:0.##}%] h-[{bottom - top + 4:0.##}%]")]);
            }
        });
    }

    private void RenderReport(IView page, Walk walk, Part part) =>
        page.Box(["min-h-0 flex-1 overflow-y-auto"], content: scroll => scroll.Column(["mx-auto w-full max-w-5xl gap-8 p-5 pb-16 lg:p-10"], content: report =>
        {
            report.Column(["gap-4"], content: top =>
            {
                top.Text(["block text-muted-foreground"], text: $"{Short(walk.Brief)}, {walk.At:d MMMM yyyy}");
                top.Heading(["font-heading text-4xl lg:text-6xl font-semibold tracking-tight leading-[1.02]"], text: Count(walk), level: 1);

                if (walk.Summary.Length > 0)
                {
                    top.Text(["block max-w-2xl text-lg lg:text-xl leading-snug text-muted-foreground"], text: walk.Summary);
                }

                RenderProblem(top);
                top.Row(["flex-wrap items-center gap-2"], content: row =>
                {
                    if (part >= Part.Helper)
                    {
                        row.Button([Button.PrimaryMd, Round], text: _isShared.Value ? "Sharing" : "Share", onClick: async () => _inviting.Value = true);
                        row.Button([Button.SecondaryMd, Quiet], text: "Film more", onClick: FilmHereAsync);
                    }

                    row.Button([Button.GhostMd, Round], text: "New walk", onClick: () => GoAsync(app.JoinUrl(new { })));
                });

                if (part >= Part.Helper && _isShared.Value)
                {
                    top.Text(["block text-sm font-semibold"], text: "Shared. People with the link get this list, and see the camera live when you film more.");
                }

                RenderUnchecked(top, walk, part >= Part.Helper);
            });

            foreach (var (place, snags) in walk.ByPlace())
            {
                report.Column(["gap-3"], key: $"place-{place}", content: section =>
                {
                    section.Heading(["font-heading text-2xl font-semibold"], text: place, level: 2);
                    section.Box(["grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3"], content: grid =>
                    {
                        foreach (var snag in snags)
                        {
                            RenderCard(grid, snag, part);
                        }
                    });
                });
            }

            if (part >= Part.Helper)
            {
                RenderFoot(report, walk, part);
                RenderInvite(report, "Share the list", "People with the link get this list and these close-ups, except the faults that say only you see them. Nothing else of what you filmed was kept.", "Share the list");
            }
        }));

    private static string Count(Walk walk)
    {
        var open = walk.Listed.Count(s => !s.IsFixed);
        return open switch { 0 when walk.Listed.Any() => "All fixed", 0 => "Nothing on the list", 1 => "1 thing to fix", _ => $"{open} things to fix" };
    }

    private void RenderCard(IView grid, Snag snag, Part part) =>
        grid.Column([$"overflow-hidden rounded-2xl bg-card {(snag.IsFixed ? "opacity-60" : "")}"], key: $"card-{snag.Number}", content: card =>
        {
            RenderCloseup(card, snag, "w-full");
            card.Row(["items-start gap-3 p-4"], content: row =>
            {
                Sticker(row, snag.Number, snag.Grade);
                row.Column(["min-w-0 flex-1"], content: words =>
                {
                    words.Text(["block font-semibold leading-snug", snag.IsFixed ? "line-through" : ""], text: snag.What);
                    words.Text(["block text-sm text-muted-foreground"], text: Under(snag));
                    RenderOnlyYou(words, snag, part >= Part.Helper);
                });
            });
            card.Row(["mt-auto items-center justify-between gap-2 px-2 pb-2"], content: row =>
            {
                row.Button([Button.GhostSm, Round], text: snag.IsFixed ? "Not fixed" : "Mark fixed", onClick: async () => Touch(snag.Number, s => s with { IsFixed = !snag.IsFixed }, Part.Watcher));

                if (part >= Part.Helper)
                {
                    row.Button([Button.GhostSm, Round, "text-muted-foreground"], text: "Not a fault", onClick: async () => Touch(snag.Number, s => s with { IsRemoved = true }, Part.Helper));
                }
            });
        });

    private void RenderFoot(IView report, Walk walk, Part part) =>
        report.Row(["flex-wrap items-center gap-2 border-t border-border pt-4"], key: "foot", content: foot =>
        {
            if (walk.Snags.LastOrDefault(s => s.IsRemoved) is { } removed)
            {
                foot.Button([Button.GhostSm, Round], text: $"Put back fault {removed.Number}", onClick: async () => Touch(removed.Number, s => s with { IsRemoved = false }, Part.Helper));
            }

            if (part == Part.Owner)
            {
                RenderDelete(foot);
            }
        });

    private void RenderDelete(IView row)
    {
        row.Button([Button.GhostSm, Round, "text-muted-foreground"], text: _deleting.Value ? "Yes, delete it" : "Delete walk", onClick: async () =>
        {
            if (_deleting.Value)
            {
                await DeleteAsync();
            }

            _deleting.Value = true;
        });

        if (_deleting.Value)
        {
            row.Button([Button.GhostSm, Round], text: "Keep it", onClick: async () => _deleting.Value = false);
        }
    }
}
