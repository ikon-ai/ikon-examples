public partial class BetweenUsApp
{
    /// <summary>The colours of one sheet.</summary>
    /// <param name="Sheet">The sheet and the words on it.</param>
    /// <param name="Soft">A patch on the sheet, a little apart from it.</param>
    /// <param name="Quiet">Words that matter less.</param>
    /// <param name="Solid">The opposite of the sheet: the talk button and the main choice.</param>
    private sealed record Look(string Sheet, string Soft, string Quiet, string Solid, string Edge);

    private static readonly Look Pale = new("bg-[#F3EEE3] text-[#12241F]", "bg-[#E6DFD1] text-[#12241F]", "text-[#5C6660]", "bg-[#12241F] text-[#F3EEE3]", "border-[#CFC6B4]");
    private static readonly Look Dark = new("bg-[#12241F] text-[#F3EEE3]", "bg-[#213D35] text-[#F3EEE3]", "text-[#9DB0A7]", "bg-[#F3EEE3] text-[#12241F]", "border-[#35554B]");

    // Messages that say what to do next and are no failure
    private static readonly HashSet<string> Calm = ["unheard", "cut", "dayUsed", "micDayUsed", "voiceDayUsed", "unspoken", "otherTalks", "ended", "long"];

    private const string RoundButton = "flex size-11 shrink-0 cursor-pointer items-center justify-center rounded-full outline-none transition-colors focus-visible:ring-2 focus-visible:ring-[#FF5A36] disabled:pointer-events-none disabled:opacity-40";
    private const string Choice = "flex h-11 cursor-pointer items-center justify-center rounded-full px-5 text-base font-medium outline-none transition-transform active:scale-95 focus-visible:ring-2 focus-visible:ring-[#FF5A36]";

    private static Look LookOf(Side side) => side == Side.Near ? Pale : Dark;

    private static Dictionary<string, object> Direction(string language) => new() { ["dir"] = language == "ar" ? "rtl" : "ltr", ["lang"] = language };

    private void Render(UIView view)
    {
        var me = ReactiveScope.UserId;
        var room = _room.Value;

        if (RoomCode.Length == 0)
        {
            // The page goes to a new conversation at once, unless the person has opened too many today
            Lone(view, _problem.Value is { } why ? Say(why, _locale.Value) : null);
            return;
        }

        if (!room.IsHere(me))
        {
            Door(view, room, me);
            return;
        }

        var isBoth = room.Holds(me, Side.Near) && room.Holds(me, Side.Far);

        view.Box(["relative grid h-dvh w-full overflow-hidden bg-background text-foreground", isBoth ? "grid-rows-2 md:grid-cols-2 md:grid-rows-1" : "grid-rows-1"], content: view =>
        {
            if (isBoth)
            {
                Half(view, room, Side.Far, isAcross: true);
                Half(view, room, Side.Near, isAcross: false);
            }
            else
            {
                Half(view, room, room.Holds(me, Side.Near) ? Side.Near : Side.Far, isAcross: false);
            }

            if (isBoth)
            {
                // Where the two sheets meet. It lights up while a microphone is open or a voice speaks
                view.Box(["pointer-events-none absolute left-0 top-1/2 z-10 h-[3px] w-full -translate-y-1/2 bg-[#FF5A36] transition-opacity duration-300 md:left-1/2 md:top-0 md:h-full md:w-[3px] md:-translate-x-1/2 md:translate-y-0",
                    room.Talking != null || _voiced.Value != null ? "animate-pulse opacity-100" : "opacity-0"]);
            }

            Seam(view, room, isBoth);
            Panels(view, room, room.Languages[room.Holds(me, Side.Near) ? Side.Near : Side.Far]);
        });
    }

    private void Lone(UIView view, string? words) =>
        view.Column(["h-dvh w-full items-center justify-center gap-3 p-6", Pale.Sheet], props: Direction(_locale.Value), content: view =>
        {
            view.Heading(["text-3xl font-semibold tracking-tight"], text: "Between Us", level: 1);

            if (words != null)
            {
                view.Text(["block max-w-xs text-center text-base", Pale.Quiet], words);
            }

            // The page goes there by itself. The button is for a browser that did not follow
            view.Button([Choice, Pale.Solid], Say("newTalk", _locale.Value), key: "new", onClick: OpenOwnAsync);
        });

    /// <summary>What somebody sees who opened a conversation that is on another phone: nothing of it, and a way to ask.</summary>
    private void Door(UIView view, Room room, string me)
    {
        var language = _locale.Value;
        var isAsking = room.Asking == me;
        var why = room.Holders.Count == 0 ? null : Rules.WhyNotAsk(room, me);

        view.Column(["relative h-dvh w-full items-center justify-center p-6", Pale.Sheet], props: Direction(language), content: view =>
        {
            view.Column(["w-full max-w-xs items-center gap-5 text-center"], content: view =>
            {
                view.Heading(["text-3xl font-semibold tracking-tight"], text: "Between Us", level: 1);
                view.Text(["block text-base", Pale.Quiet], Say(isAsking ? "asked" : why ?? "elsewhere", language));

                if (!isAsking && why == null)
                {
                    view.Button([Choice, Pale.Solid, "w-full"], Say("ask", language), key: "ask", onClick: async () => AskToJoin());
                }

                view.Button([Choice, Pale.Soft, "w-full"], Say("own", language), key: "own", onClick: OpenOwnAsync);

                if (_problem.Value is { } problem)
                {
                    view.Text(["block text-sm", Pale.Quiet], Say(problem, language));
                }

                view.Row(["flex-wrap items-center justify-center gap-x-4 gap-y-1"], content: view =>
                {
                    view.Button(["cursor-pointer text-sm underline underline-offset-4", Pale.Quiet], Say("where", language), key: "where", onClick: async () => _panel.Value = "where");
                    view.Button(["cursor-pointer text-sm underline underline-offset-4", Pale.Quiet], Say("forget", language), key: "forget", onClick: async () => _panel.Value = "forget");
                });
            });

            Panels(view, room, language);
        });
    }

    private async Task OpenOwnAsync()
    {
        if (await WhyNotTakeAsync(ReactiveScope.UserId, Costly.Rooms) is { } why)
        {
            _problem.Value = why;
            return;
        }

        await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = RandomNumberGenerator.GetString(Letters, RoomLength) }), ReactiveScope.ClientId);
    }

    private void Half(UIView view, Room room, Side side, bool isAcross)
    {
        var isBoth = room.Holders[Side.Near] == room.Holders[Side.Far];
        var look = LookOf(side);
        var language = room.Languages[side];
        var lines = room.IsSample ? SampleFor(side, language) : Rules.ShownTo(room, side);
        var live = _live.Value.GetValueOrDefault(side);
        var notice = _notices.Value.GetValueOrDefault(side);
        var whyNot = Rules.WhyNotTalk(room, ReactiveScope.UserId, side);

        // On one phone the far half is read from the other side of the table. Side by side on a wide screen, nobody sits across
        view.Column(["relative min-h-0 min-w-0 overflow-hidden", look.Sheet, isAcross ? "row-start-1 max-md:rotate-180 md:col-start-2" : isBoth ? "row-start-2 md:col-start-1 md:row-start-1" : ""], key: $"half-{side}", props: new Dictionary<string, object> { ["lang"] = language }, content: view =>
        {
            // The name of the language again, very large and very faint, so that a glance from either side of the table tells whose sheet this is
            view.Text(["pointer-events-none absolute inset-x-4 top-12 select-none truncate text-7xl font-bold leading-none opacity-[0.07] md:top-16 md:text-9xl", isAcross ? "md:text-right" : "", lines.Count > 2 ? "max-md:hidden" : ""], Languages.Of(language).Name, props: new Dictionary<string, object> { ["aria-hidden"] = "true" });

            view.Row(["z-[1] shrink-0 items-center gap-2 px-4 pt-4", isAcross ? "md:flex-row-reverse" : ""], content: view =>
            {
                view.Button(["flex h-10 cursor-pointer items-center gap-1.5 rounded-full px-4 text-base font-semibold outline-none focus-visible:ring-2 focus-visible:ring-[#FF5A36]", look.Soft],
                    key: "language", ariaLabel: Say("language", language), onClick: async () => _choosing.Value = side, content: view =>
                    {
                        view.Text(text: Languages.Of(language).Name);
                        view.Icon(["size-4 opacity-60"], name: "chevron-down");
                    });

                if (room.IsSample)
                {
                    view.Text(["rounded-full border px-3 py-1 text-xs font-semibold uppercase tracking-widest", look.Edge, look.Quiet], Say("sample", language));
                }
            });

            // Drawn from the newest line upwards, so the newest stays in view without any scrolling by the page, and the older ones are a swipe away
            // Older lines fade out under the top of the sheet. The words run the way the language is written
            view.Column(["z-[1] min-h-0 flex-1 flex-col-reverse gap-3 overflow-y-auto px-5 py-3 [scrollbar-width:none] [mask-image:linear-gradient(to_bottom,transparent,black_3rem)] md:px-10"], key: "lines", props: Direction(language), content: view =>
            {
                if (live != null)
                {
                    view.Text(["block self-end max-w-[88%] rounded-3xl px-4 py-2 text-base italic", look.Soft], live, key: "live");
                }

                for (var i = lines.Count - 1; i >= 0; i--)
                {
                    Said(view, lines[i], look, language, isLatest: i == lines.Count - 1 && live == null);
                }
            });

            if (notice != null)
            {
                view.Row(["z-[1] mx-4 mb-2 shrink-0 items-center gap-2 rounded-2xl px-4 py-2", look.Soft], key: "notice", props: Direction(language), content: view =>
                {
                    view.Icon(["size-4 shrink-0", Calm.Contains(notice) ? "" : "text-[#FF5A36]"], name: Calm.Contains(notice) ? "info" : "triangle-alert");
                    view.Text(["block min-w-0 flex-1 text-sm"], Say(notice, language));
                    view.Button(["cursor-pointer rounded-full p-1 outline-none focus-visible:ring-2 focus-visible:ring-[#FF5A36]"], key: "dismiss", ariaLabel: Say("close", language), onClick: async () => Tell(side, null), content: view => view.Icon(["size-4"], name: "x"));
                });
            }

            if (_typing.Value.Contains(side))
            {
                var draft = side == Side.Near ? _nearDraft : _farDraft;
                view.Row(["z-[1] mx-4 mb-2 shrink-0 items-center gap-2"], key: "type", props: Direction(language), content: view =>
                {
                    view.TextField(["h-11 min-w-0 flex-1 rounded-full border-0 px-4 text-base outline-none placeholder:opacity-50 focus-visible:ring-2 focus-visible:ring-[#FF5A36]", look.Soft],
                        bind: draft, key: "words", placeholder: Say("typeHere", language), ariaLabel: Say("typeHere", language), maxLength: Rules.LongestLine, disabled: whyNot is "ended" or "long",
                        onSubmit: async words => await TypedAsync(side, words));
                    view.Button([RoundButton, look.Solid], key: "send", ariaLabel: Say("send", language), disabled: whyNot is "ended" or "long", onClick: async () => await TypedAsync(side, draft.Value),
                        content: view => view.Icon(["size-5"], name: "arrow-up"));
                });
            }

            view.Row(["z-[1] shrink-0 items-center justify-between px-5 pb-5 pt-1"], content: view =>
            {
                view.Button([RoundButton, look.Soft], key: "keyboard", ariaLabel: Say("typeHere", language), onClick: async () => _typing.Value = _typing.Value.Contains(side) ? _typing.Value.Remove(side) : _typing.Value.Add(side),
                    content: view => view.Icon(["size-5"], name: "keyboard"));

                view.Column(["items-center gap-5"], content: view =>
                {
                    // The colours of a press come from the page itself, so they show in the frame of the press
                    view.PushToTalkButton([
                            "relative flex size-20 shrink-0 cursor-pointer touch-none select-none items-center justify-center rounded-full shadow-lg outline-none transition-all duration-150",
                            "focus-visible:ring-4 focus-visible:ring-[#FF5A36]/60 disabled:cursor-default disabled:opacity-30 disabled:shadow-none",
                            "data-[ikon-capture-state=pressed]:scale-95 data-[ikon-capture-state=pressed]:bg-[#FF5A36] data-[ikon-capture-state=pressed]:text-[#12241F]",
                            "data-[ikon-capture-state=live]:scale-110 data-[ikon-capture-state=live]:bg-[#FF5A36] data-[ikon-capture-state=live]:text-[#12241F] data-[ikon-capture-state=live]:shadow-[0_0_0_9px_rgba(255,90,54,0.28)]",
                            "data-[ikon-capture-state=ready]:ring-4 data-[ikon-capture-state=ready]:ring-[#4FB286]",
                            "data-[ikon-capture-state=denied]:bg-[#B3261E] data-[ikon-capture-state=denied]:text-white data-[ikon-capture-state=unavailable]:bg-[#B3261E] data-[ikon-capture-state=unavailable]:text-white",
                            look.Solid,
                        ],
                        key: $"talk-{side}", holdReleaseDelayMs: AfterRelease, disabled: whyNot != null, ariaLabel: Say("hold", language),
                        permissionText: "", permissionDeniedText: "",
                        onCaptureStart: async _ => _pressed[ReactiveScope.ClientId] = side,
                        onCaptureStop: async _ => _pressed.TryRemove(KeyValuePair.Create(ReactiveScope.ClientId, side)),
                        onPermissionChanged: async e => Tell(side, e.State is MediaPermissionState.Denied or MediaPermissionState.Unavailable ? "blocked" : null),
                        content: view => view.Icon(["size-8"], name: "mic"));
                    view.Text(["block text-center text-sm font-medium", look.Quiet], Say(whyNot is "otherTalks" or "ended" or "long" ? whyNot : room.Talking == side ? "listening" : "hold", language));
                });

                // As wide as the button on the other side, so that the talk button is in the middle
                view.Box(["size-11 shrink-0"]);
            });

            if (_choosing.Value == side)
            {
                LanguageList(view, room, side, look);
            }

            if (room.Ending is { } ending)
            {
                Parting(view, room, ending, side, look);
            }
        });
    }

    private async Task TypedAsync(Side side, string words)
    {
        // What was typed stays until it is in the conversation, so a refusal loses nothing
        if (await SayTypedAsync(side, words))
        {
            (side == Side.Near ? _nearDraft : _farDraft).Value = "";
        }
    }

    private void Said(UIView view, Shown line, Look look, string language, bool isLatest)
    {
        if (!line.IsMine)
        {
            // What the other half said is what this half is here to read, so it is the largest text to read on the sheet
            view.Row(["items-start gap-2", isLatest ? "" : "opacity-60"], key: $"line-{line.Number}", props: Direction(line.Language), content: view =>
            {
                if (_voiced.Value == line.Number)
                {
                    view.Icon(["mt-1.5 size-5 shrink-0 animate-pulse text-[#FF5A36]"], name: "volume-2");
                }

                view.Text(["block min-w-0 break-words font-medium", !isLatest ? "text-lg leading-snug" : line.Text.Length <= 90 ? "text-3xl leading-tight md:text-4xl md:leading-tight" : "text-2xl leading-snug"], line.Text);
            });
            return;
        }

        view.Column(["max-w-[88%] items-end gap-1.5 self-end"], key: $"line-{line.Number}", content: view =>
        {
            view.Text(["block break-words rounded-3xl px-4 py-2 text-base", look.Soft, line.State is LineState.Unsure or LineState.Stopped ? "border-2 border-dashed border-[#FF5A36]" : ""], line.Text);

            switch (line.State)
            {
                case LineState.Translating:
                {
                    view.Row(["items-center gap-1 px-2"], ariaLabel: Say("translating", language), content: view =>
                    {
                        foreach (var delay in (string[])["", "[animation-delay:150ms]", "[animation-delay:300ms]"])
                        {
                            view.Box(["size-1.5 animate-bounce rounded-full bg-[#FF5A36]", delay]);
                        }
                    });
                    break;
                }

                case LineState.Unsure:
                {
                    view.Text(["block px-1 text-right text-sm font-semibold"], Say("unsure", language));
                    view.Row(["flex-wrap justify-end gap-2"], content: view =>
                    {
                        view.Button([Choice, look.Solid, "h-10 px-4 text-sm"], Say("again", language), key: "again", onClick: async () => Change(room => Rules.TakeBack(room, ReactiveScope.UserId, line.Number)));
                        view.Button([Choice, look.Soft, "h-10 px-4 text-sm"], Say("right", language), key: "right", onClick: async () => await ConfirmAsync(line.Number));
                    });
                    break;
                }

                case LineState.Stopped:
                {
                    view.Text(["block px-1 text-right text-sm font-semibold"], Say(line.Why ?? "failed", language));
                    view.Button([Choice, look.Solid, "h-10 px-4 text-sm"], Say("again", language), key: "again", onClick: async () => Change(room => Rules.TakeBack(room, ReactiveScope.UserId, line.Number)));
                    break;
                }
            }
        });
    }

    /// <summary>The languages, each by its own name in its own script, inside the half so that it reads the right way up for whoever chooses.</summary>
    private void LanguageList(UIView view, Room room, Side side, Look look) =>
        view.Column(["absolute inset-0 z-10 gap-2 p-4 pt-9 md:pt-4", look.Sheet], key: "languages", props: Direction(room.Languages[side]), content: view =>
        {
            view.Row(["shrink-0 items-center justify-between"], content: view =>
            {
                view.Text(["text-lg font-semibold"], Say("language", room.Languages[side]));
                view.Button([RoundButton, look.Soft], key: "close", ariaLabel: Say("close", room.Languages[side]), onClick: async () => _choosing.Value = null, content: view => view.Icon(["size-5"], name: "x"));
            });

            view.ScrollArea(["min-h-0 flex-1"], key: "list", content: view =>
                view.Box(["grid grid-cols-2 gap-2 pb-2 sm:grid-cols-3"], content: view =>
                {
                    foreach (var language in Languages.All)
                    {
                        view.Button(["flex h-12 cursor-pointer items-center justify-center rounded-2xl px-2 text-base font-medium outline-none focus-visible:ring-2 focus-visible:ring-[#FF5A36]", language.Code == room.Languages[side] ? look.Solid : look.Soft],
                            language.Name, key: language.Code, props: Direction(language.Code), onClick: async () => ChooseLanguage(side, language.Code));
                    }
                }));
        });

    /// <summary>The end of a conversation, asked of each half in its own language. Nothing is kept unless both say so.</summary>
    private void Parting(UIView view, Room room, Ending ending, Side side, Look look)
    {
        var language = room.Languages[side];

        view.Column(["absolute inset-0 z-10 items-center justify-center gap-4 p-6 text-center", look.Sheet], key: "parting", props: Direction(language), content: view =>
        {
            if (ending.IsKept)
            {
                view.Icon(["size-10 text-[#4FB286]"], name: "check");
                view.Text(["block text-2xl font-semibold"], Say("kept", language));
                view.Text(["block max-w-xs text-sm", look.Quiet], Say("keptAbout", language));
                view.Button([Choice, look.Solid], Say("newTalk", language), key: "new", onClick: async () => StartOver());
                return;
            }

            if (ending.IsSaving)
            {
                view.Text(["block text-2xl font-semibold"], Say("saving", language));
                return;
            }

            if (ending.IsFailed)
            {
                view.Text(["block text-2xl font-semibold"], Say("saveFailed", language));
                view.Row(["flex-wrap justify-center gap-3"], content: view =>
                {
                    view.Button([Choice, look.Solid], Say("retry", language), key: "retry", onClick: async () => await SaveAsync(room.Talk));
                    view.Button([Choice, look.Soft], Say("dontKeep", language), key: "drop", onClick: async () => StartOver());
                });
                return;
            }

            view.Text(["block text-2xl font-semibold"], Say("keepAsk", language));
            view.Text(["block max-w-xs text-sm", look.Quiet], Say("keepAbout", language));

            if (ending.Keeps.ContainsKey(side))
            {
                view.Text(["block rounded-full px-4 py-2 text-base font-medium", look.Soft], Say("waiting", language));
                return;
            }

            view.Row(["flex-wrap justify-center gap-3"], content: view =>
            {
                view.Button([Choice, look.Solid], Say("keep", language), key: "keep", onClick: async () => await VoteAsync(side, true));
                view.Button([Choice, look.Soft], Say("dontKeep", language), key: "drop", onClick: async () => await VoteAsync(side, false));
            });
        });
    }

    /// <summary>The few controls that belong to both halves, where the two sheets meet.</summary>
    private void Seam(UIView view, Room room, bool isBoth)
    {
        var me = ReactiveScope.UserId;
        var language = room.Languages[room.Holds(me, Side.Near) ? Side.Near : Side.Far];

        view.Row(["absolute z-20 items-center gap-1 rounded-full border border-[#CFC6B4] bg-[#FBF8F1] p-1 text-[#12241F] shadow-lg", isBoth ? "left-1/2 top-1/2 -translate-x-1/2 -translate-y-1/2 md:top-9" : "right-3 top-3"],
            key: "seam", props: Direction(language), content: view =>
            {
                if (room.IsSample)
                {
                    view.Button(["flex h-9 cursor-pointer items-center gap-1.5 rounded-full px-3 text-sm font-semibold outline-none hover:bg-[#E6DFD1] focus-visible:ring-2 focus-visible:ring-[#FF5A36]"],
                        key: "play", onClick: async () => PlaySample(), content: view =>
                        {
                            view.Icon(["size-4"], name: _samplePlaying.Value ? "square" : "play");
                            view.Text(["whitespace-nowrap"], Say(_samplePlaying.Value ? "stop" : "play", language));
                        });
                }
                else
                {
                    view.Button(["flex h-9 cursor-pointer items-center rounded-full px-4 text-sm font-semibold outline-none hover:bg-[#E6DFD1] focus-visible:ring-2 focus-visible:ring-[#FF5A36] disabled:pointer-events-none disabled:opacity-40"],
                        Say("end", language), key: "end", disabled: !Rules.CanEnd(room), onClick: async () => End());
                }

                view.Button(["relative flex size-9 cursor-pointer items-center justify-center rounded-full outline-none hover:bg-[#E6DFD1] focus-visible:ring-2 focus-visible:ring-[#FF5A36]"],
                    key: "phone", ariaLabel: Say("addPhone", language), onClick: async () => _panel.Value = "phone", content: view =>
                    {
                        view.Icon(["size-5"], name: room.IsOnTwoPhones ? "smartphone-nfc" : "smartphone");

                        if (room.IsOnTwoPhones)
                        {
                            view.Box(["absolute right-1 top-1 size-2.5 rounded-full bg-[#4FB286] ring-2 ring-[#FBF8F1]"]);
                        }
                    });
                view.Button(["flex size-9 cursor-pointer items-center justify-center rounded-full outline-none hover:bg-[#E6DFD1] focus-visible:ring-2 focus-visible:ring-[#FF5A36]"],
                    key: "more", ariaLabel: Say("more", language), onClick: async () => _panel.Value = "more", content: view => view.Icon(["size-5"], name: "ellipsis"));
            });
    }

    private void Panels(UIView view, Room room, string language)
    {
        var me = ReactiveScope.UserId;
        var isAsked = room.Asking != null && room.Holds(me, Side.Near) && !room.IsOnTwoPhones;

        // The question about a phone that asks to join comes before anything else that is open
        var panel = isAsked ? "" : _panel.Value;
        Func<bool, Task> close = async isOpen =>
        {
            if (!isOpen)
            {
                _panel.Value = "";
                _reading.Value = null;
            }
        };

        // Somebody with the code asks to join. They see and hear nothing until the phone that holds the conversation lets them in
        if (isAsked && room.Asking is { } asking)
        {
            view.AlertDialog(key: "asking", open: true, title: Say("wantsIn", language), description: Say("wantsInAbout", language), cancelLabel: Say("no", language), actionLabel: Say("letIn", language),
                onAction: async () => AnswerAsking(asking, true),
                onOpenChange: async isOpen =>
                {
                    if (!isOpen)
                    {
                        AnswerAsking(asking, false);
                    }
                });
        }

        view.Dialog(key: "phone", open: panel == "phone", onOpenChange: close, title: Say(room.IsOnTwoPhones ? "twoPhones" : "addPhone", language), description: Say(room.IsOnTwoPhones ? "twoPhonesAbout" : "addPhoneAbout", language),
            contentStyle: ["default", "max-w-sm"], content: view =>
            {
                var url = app.JoinUrl(new { room = RoomCode });
                view.Column(["items-center gap-4"], props: Direction(language), content: view =>
                {
                    if (!room.IsOnTwoPhones && room.IsHere(me))
                    {
                        view.QR(["size-44 rounded-2xl bg-white p-2"], value: url, alt: Say("addPhone", language));
                        view.Text(["block font-mono text-4xl font-semibold tracking-[0.3em]"], RoomCode, props: new Dictionary<string, object> { ["dir"] = "ltr" });
                        view.ActionButton([Button.OutlineMd, "w-full"], text: Say(_isCopied.Value ? "copied" : "copy", language), options: new CopyToClipboardActionOptions { Text = url },
                            onActionComplete: async _ => _isCopied.Value = true, key: "copy");
                    }

                    view.Row(["w-full items-end gap-2"], content: view =>
                    {
                        view.TextField(["default", "min-w-0 flex-1 font-mono uppercase tracking-widest"], label: Say("otherCode", language), bind: _codeDraft, key: "code", maxLength: RoomLength, autoComplete: "off",
                            onSubmit: async _ => await GoToCodeAsync());
                        view.Button([Button.PrimaryMd], Say("join", language), key: "join", onClick: GoToCodeAsync);
                    });
                });
            });

        view.Dialog(key: "more", open: panel == "more", onOpenChange: close, title: "Between Us", description: Say("intro", language), contentStyle: ["default", "max-w-sm"], content: view =>
            view.Column(["gap-2"], props: Direction(language), content: view =>
            {
                view.Button([Button.OutlineMd, "w-full justify-start gap-2"], Say("keptList", language), key: "kept", icon: "bookmark", onClick: OpenKeptAsync);
                view.Button([Button.OutlineMd, "w-full justify-start gap-2"], Say("where", language), key: "where", icon: "shield-check", onClick: async () => _panel.Value = "where");
                view.Button([Button.OutlineErrorMd, "w-full justify-start gap-2"], Say("forget", language), key: "forget", icon: "trash-2", onClick: async () => _panel.Value = "forget");
            }));

        view.Dialog(key: "where", open: panel == "where", onOpenChange: close, title: Say("where", language), contentStyle: ["default", "max-w-md"], content: view =>
            view.Column(["gap-3"], props: Direction(language), content: view =>
            {
                foreach (var part in (string[])["whereHeard", "whereChecked", "whereTranslated", "whereSpoken", "whereKept"])
                {
                    view.Text(["block text-sm text-foreground"], Say(part, language));
                }
            }));

        view.Dialog(key: "kept", open: panel == "kept", onOpenChange: close, title: Say("keptList", language), description: Say("keptListAbout", language), contentStyle: ["default", "max-w-md"], content: view =>
            view.Column(["max-h-[60dvh] gap-2 overflow-y-auto"], props: Direction(language), content: view => KeptList(view, language)));

        view.OnlyHumansAct(view =>
            view.AlertDialog(key: "forgetting", open: panel == "forget", onOpenChange: close, title: Say("forget", language), description: Say("forgetAsk", language),
                cancelLabel: Say("cancel", language), actionLabel: Say("forgetDo", language), destructive: true, onAction: ForgetMeAsync));
    }

    private async Task GoToCodeAsync()
    {
        var code = string.Concat(_codeDraft.Value.ToUpperInvariant().Where(Letters.Contains));

        if (code.Length == RoomLength && code != RoomCode)
        {
            await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = code }), ReactiveScope.ClientId);
        }
    }

    private void KeptList(UIView view, string language)
    {
        if (_reading.Value is { } kept)
        {
            view.Row(["items-center justify-between gap-2"], content: view =>
            {
                view.Button([Button.GhostSm, "gap-1"], Say("back", language), key: "back", icon: "chevron-left", onClick: async () => _reading.Value = null);
                view.OnlyHumansAct(view => view.Button([Button.OutlineErrorSm], Say("delete", language), key: "delete", icon: "trash-2", onClick: async () => await DeleteKeptAsync(kept.Id)));
            });

            foreach (var line in kept.Lines)
            {
                view.Column(["gap-0.5 rounded-2xl p-3", line.Side == Side.Near ? "bg-muted" : "bg-[#12241F] text-[#F3EEE3]"], key: $"kept-{line.Number}", content: view =>
                {
                    view.Text(["block text-sm font-semibold"], line.Original, props: Direction(line.From));
                    view.Text(["block text-sm opacity-75"], line.Translation, props: Direction(line.To));
                });
            }

            return;
        }

        if (_titles.Value is not { } titles)
        {
            view.Skeleton(["h-12 w-full rounded-2xl"]);
            return;
        }

        if (titles.Count == 0)
        {
            view.EmptyState(title: Say("noneKept", language), description: Say("noneKeptAbout", language), icon: "bookmark");
            return;
        }

        foreach (var title in titles)
        {
            view.Button([Button.OutlineMd, "h-auto w-full justify-between gap-3 py-3"], key: title.Id, onClick: async () => await ReadKeptAsync(title.Id), content: view =>
            {
                view.Column(["items-start gap-0.5"], content: view =>
                {
                    view.Text(["text-sm font-semibold"], $"{Languages.Of(title.Near).Name} · {Languages.Of(title.Far).Name}");
                    view.Text(["text-xs text-muted-foreground"], title.At.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC");
                });
                view.Icon(["size-4"], name: "chevron-right");
            });
        }
    }
}
