public partial class DeepSixApp
{
    private const string RoundButton = "pointer-events-auto size-11 rounded-full p-0 shadow-md";

    private static readonly ClientAudioCaptureOptions Microphone = new() { AutoGainControl = true, EchoCancellation = true, NoiseSuppression = true };

    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isSettings = new(false);

    /// <summary>The log that a page was opened to read. IsLoaded tells a log that is gone from one that is still on its way.</summary>
    private readonly ClientReactive<(bool IsLoaded, DiveLog? Log, bool IsFailed)> _logPage = new((false, null, false));

    private void Render(UIView view)
    {
        if (app.Clients[ReactiveScope.ClientId] is not { } client)
        {
            return;
        }

        if (client.Parameters.Log is { Length: > 0 })
        {
            LogPage(view);
            return;
        }

        view.Box(["relative h-dvh w-full overflow-hidden bg-[#0B5E78] text-foreground select-none"], content: view =>
        {
            if (_view.Value is not { } at)
            {
                return;
            }

            var isStage = IsStage(client.Parameters);
            var isMenu = _isTyping.Value || _isInviting.Value || _isSettings.Value || _isMissions.Value;
            view.Boat(at.Number, at.Mission, at.Brief, at.Holders, isStage ? "stage" : "play", isMenu, PageOpenAsync, LetGoAsync);
            TopButtons(view, isStage);

            if (at.Ending != Ending.None)
            {
                Result(view, at, isStage);
            }
            else if (!isStage)
            {
                Talk(view);
            }

            if (isStage && at.People < 4)
            {
                view.Column(["absolute bottom-6 right-6 w-48 items-center gap-2 rounded-3xl bg-white p-4 shadow-xl"], key: "aboard", content: view =>
                {
                    view.QR(["size-40"], value: RoomLink, size: 160, alt: "Join with a phone");
                    view.Text(["text-center text-base font-bold leading-tight"], "Scan to take a station");
                });
            }

            if (at.Vote is { } vote && at.Ending == Ending.None)
            {
                Vote(view, vote, isStage);
            }
            else if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-16 z-20 mx-auto max-w-md"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            MissionsDialog(view);
            InviteDialog(view, at);
            SettingsDialog(view);
        });
    }

    private void TopButtons(UIView view, bool isStage) =>
        view.Row(["pointer-events-none absolute right-3 top-3 z-10 gap-2"], key: "menu", content: view =>
        {
            view.Button([Button.SecondaryMd, RoundButton], key: "missions", icon: "map", ariaLabel: "Missions", tooltip: "Missions", onClick: async () => _isMissions.Value = true);
            view.Button([Button.SecondaryMd, RoundButton], key: "invite", icon: "users", ariaLabel: "Dive with friends", tooltip: "Dive with friends", onClick: async () => _isInviting.Value = true);

            if (!isStage)
            {
                view.Button([Button.SecondaryMd, RoundButton], key: "settings", icon: "settings", ariaLabel: "Settings", tooltip: "Settings", onClick: async () => _isSettings.Value = true);
            }
        });

    /// <summary>Hold the button and talk to the captain, or type.</summary>
    private void Talk(UIView view)
    {
        view.Row(["absolute bottom-3 left-3 z-10 w-[calc(100%-24px)] items-center gap-2 lg:left-6 lg:bottom-5 lg:w-[380px]"], key: "talk-row", content: view =>
        {
            view.PushToTalkButton(["default", MicButton.States, "h-14 min-w-0 flex-1 rounded-full bg-[#E2452F] px-4 text-lg font-heading text-white shadow-[0_5px_0_#8E2415] hover:bg-[#E2452F] active:translate-y-1"],
                key: "talk", text: "Hold to talk", permissionText: "Turn on the mic", permissionDeniedText: "Mic is blocked", holdReleaseDelayMs: 300, audioOptions: Microphone);
            view.Button([Button.SecondaryMd, "size-12 shrink-0 rounded-full p-0 shadow-md"], key: "type", icon: _isTyping.Value ? "x" : "keyboard", ariaLabel: _isTyping.Value ? "Close the keyboard" : "Type to the captain",
                onClick: async () => _isTyping.Value = !_isTyping.Value);
        });

        if (_isTyping.Value)
        {
            view.Box(["absolute bottom-20 left-3 z-10 w-[calc(100%-24px)] lg:left-6 lg:bottom-24 lg:w-[380px]"], key: "typing", content: view =>
                view.TextField(["default", "h-12 rounded-full bg-background text-base shadow-lg"], key: "words", placeholder: "Say something to the captain", ariaLabel: "What you say to the captain", maxLength: LongestSaid, clearOnSubmit: true, autoFocus: true,
                    onSubmit: TypeAsync));
        }
    }

    private static string TitleOf(Ending ending) => ending switch { Ending.Surfaced => "Sunlight", Ending.Crushed => "The hull gave way", Ending.OutOfTime => "Out of time", _ => "Out of air" };

    /// <summary>Somebody who did not begin this dive wants to begin again, so everybody on board is asked.</summary>
    private void Vote(UIView view, VoteView vote, bool isStage) =>
        view.Column(["absolute inset-x-3 top-16 z-20 mx-auto max-w-sm gap-3 rounded-3xl bg-background p-4 shadow-2xl", "motion-[0:opacity-0_translate-y-[-12px],100:opacity-100_translate-y-0] motion-duration-200ms motion-fill-both"], key: "vote", content: view =>
        {
            view.Text(["font-heading text-xl leading-tight"], $"Start over with {vote.Mission}?");
            view.Text(["text-base text-muted-foreground"], $"{vote.Agreed} of {vote.Of} say yes");

            if (isStage)
            {
                return;
            }

            view.Row(["gap-2"], content: view =>
            {
                if (!vote.HasAgreed)
                {
                    view.Button([Button.PrimaryLg, "h-12 flex-1 rounded-full font-heading"], "Yes", key: "yes", onClick: () => AnswerAsync(true));
                }

                view.Button([Button.SecondaryLg, "h-12 flex-1 rounded-full"], vote.HasAgreed ? "Never mind" : "No", key: "no", onClick: () => AnswerAsync(false));
            });
        });

    private void Result(UIView view, BoatView at, bool isStage)
    {
        view.Column(["absolute inset-x-3 bottom-4 z-10 mx-auto max-w-md gap-3 rounded-3xl bg-background p-5 shadow-2xl lg:left-8 lg:right-auto lg:bottom-8", "motion-[0:opacity-0_translate-y-[24px],100:opacity-100_translate-y-0] motion-duration-500ms motion-delay-[2500ms] motion-fill-both"],
            key: $"result-{at.Number}", content: view =>
            {
                view.Text(["font-heading text-3xl leading-none"], TitleOf(at.Ending));

                if (at.Log is { } log)
                {
                    view.Text(["text-base text-muted-foreground"], $"{at.Mission} · {Logbook.Clock(log.Seconds)} · deepest {log.Deepest.ToString(CultureInfo.InvariantCulture)} m");
                    Highlights(view, log);
                }

                if (isStage)
                {
                    return;
                }

                view.Row(["gap-2"], content: view =>
                {
                    view.Button([Button.PrimaryLg, "h-14 flex-1 rounded-full text-lg font-heading"], "Dive again", key: "again", onClick: () => DiveAgainAsync(null));
                    view.Button([Button.SecondaryLg, "h-14 rounded-full px-5"], "Missions", key: "other", onClick: async () => _isMissions.Value = true);
                });

                if (at.LogId is { } id)
                {
                    view.CopyField(app.JoinUrl(new { log = id }), label: "The log of this dive, to share", style: ["default", "w-full"]);
                }
                else if (at.IsLogLost)
                {
                    view.Text(["text-sm text-muted-foreground"], "The log of this dive couldn't be saved, so it has no link.", key: "log-lost");
                }
            });
    }

    private static void Highlights(UIView view, DiveLog log)
    {
        foreach (var (moment, label, colour) in new[] { (log.Best, "Best", "bg-[#1F9D8B]"), (log.Worst, "Worst", "bg-[#E2452F]") })
        {
            if (moment == null)
            {
                continue;
            }

            view.Row(["items-center gap-3"], key: label, content: view =>
            {
                view.Text([$"w-16 shrink-0 rounded-full {colour} py-1 text-center text-sm font-bold text-white"], label);
                view.Text(["min-w-0 flex-1 text-base leading-snug"], $"{moment.Text} ({Logbook.Clock(moment.At)})");
            });
        }
    }

    private async Task OpenLogPageAsync(int client, string id)
    {
        try
        {
            _logPage.SetFor(client, (true, await ReadLogAsync(id).WaitAsync(LongestRead), false));
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Log {Short(id)} could not be read: {e.GetType().Name}");
            _logPage.SetFor(client, (true, null, true));
        }
    }

    private void LogPage(UIView view) =>
        view.ScrollArea(rootStyle: ["h-dvh w-full bg-background"], content: view =>
            view.Column([Layout.Page, "max-w-2xl gap-5 py-8"], content: view =>
            {
                var (isLoaded, log, isFailed) = _logPage.Value;

                if (!isLoaded)
                {
                    view.Text(["text-muted-foreground"], "Opening the log");
                    return;
                }

                if (log == null)
                {
                    view.EmptyState(title: isFailed ? "The log can't be read right now" : "This log is gone", description: isFailed ? "Open the link again in a moment." : "Its crew deleted it, or nobody has opened it for 90 days.");
                    view.Button([Button.PrimaryLg, "self-start rounded-full font-heading"], "Dive yourself", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
                    return;
                }

                view.Column(["gap-1"], content: view =>
                {
                    view.Text(["text-sm font-bold uppercase tracking-widest text-muted-foreground"], "Deep Six · dive log");
                    view.Text(["font-heading text-4xl leading-none"], log.Mission);
                    view.Text(["text-lg"], $"{TitleOf(log.Ending)} · {Logbook.Clock(log.Seconds)} · deepest {log.Deepest.ToString(CultureInfo.InvariantCulture)} m");
                });
                view.Profile(log.Profile, [.. new[] { (log.Best, 1.0), (log.Worst, 0.0) }.Where(m => m.Item1 != null).Select(m => new[] { m.Item1!.At, m.Item1.Depth, m.Item2 })]);
                view.Column(["gap-2"], content: view => Highlights(view, log));
                view.Row(["flex-wrap gap-2"], content: view =>
                {
                    foreach (var station in Enum.GetValues<Station>())
                    {
                        var isPerson = log.Stations.ElementAtOrDefault((int)station);
                        view.Text([$"rounded-full border border-border px-3 py-1 text-sm {(isPerson ? "bg-[#F2B63D] font-bold" : "text-muted-foreground")}"], $"{station}: {(isPerson ? "a person" : "computer")}", key: station.ToString());
                    }
                });
                view.Column(["gap-0 rounded-2xl border border-border bg-card"], content: view =>
                {
                    foreach (var (moment, i) in log.Moments.Select((m, i) => (m, i)))
                    {
                        view.Row([$"items-baseline gap-3 px-4 py-2 {(i > 0 ? "border-t border-border" : "")}"], key: $"m{i}", content: view =>
                        {
                            view.Text(["w-12 shrink-0 font-mono text-sm text-muted-foreground"], Logbook.Clock(moment.At));
                            view.Text(["min-w-0 flex-1 text-base"], moment.Text);
                            view.Text([$"shrink-0 text-sm font-bold {(moment.Score > 0 ? "text-[#1F9D8B]" : "text-[#E2452F]")}"], moment.Score > 0 ? "good" : "bad");
                        });
                    }
                });
                view.Button([Button.PrimaryLg, "self-start rounded-full font-heading"], "Dive yourself", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
            }));

    private void MissionsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-lg max-h-[88dvh] overflow-y-auto"], title: "Missions", description: "", open: _isMissions.Value, onOpenChange: async open => _isMissions.Value = open, content: view =>
            view.Column(["gap-3"], content: view =>
            {
                foreach (var mission in ReadyMissions.All.Select(m => new MissionCard(m.Id, m.Name, m.Brief)).Concat(_missions.Value))
                {
                    view.Row(["items-center gap-3 rounded-2xl border border-border bg-card p-3"], key: mission.Id, content: view =>
                    {
                        view.Column(["min-w-0 flex-1 gap-0"], content: view =>
                        {
                            view.Text(["font-heading text-xl leading-tight"], mission.Name);
                            view.Text(["text-sm text-muted-foreground"], mission.Brief);
                        });
                        view.Button([Button.PrimaryMd, "shrink-0 rounded-full"], "Dive", key: "dive", ariaLabel: $"Dive {mission.Name}", onClick: () => DiveAgainAsync(mission.Id));
                    });
                }

                view.Column(["gap-2 rounded-2xl bg-muted p-3"], content: view =>
                {
                    view.TextField(["default", "bg-background"], bind: _wish, label: "A new mission from a wish", placeholder: "A long creep past a patrol, with rocks", maxLength: LongestWish, key: "wish", onSubmit: async _ => await MakeMissionAsync());
                    view.Button([Button.SecondaryMd, "self-start rounded-full"], _isMaking.Value ? "Making and testing it" : "Make it", key: "make", disabled: _isMaking.Value, onClick: MakeMissionAsync);

                    if (_made.Value is { } made)
                    {
                        view.Text(["text-sm"], made);
                    }

                    view.Text(["text-xs text-muted-foreground"], "An AI from Anthropic reads your wish and fills in a form. The wish is not kept here. A computer crew has to survive the dive before you get it.");
                });
            }));

    private string RoomLink => app.JoinUrl(new { room = app.SessionIdentity.Room });

    private void InviteDialog(UIView view, BoatView at) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-md"], title: "Dive with friends", description: "", open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, content: view =>
        {
            if (InRoom)
            {
                view.Column(["gap-4"], content: view =>
                {
                    if (at.IsFull)
                    {
                        view.Alert("This boat is full. Whoever comes now gets a boat of their own.", tone: SemanticTone.Warning);
                    }

                    view.CopyField(RoomLink, label: "Up to four people take the stations. The first touch of a free station takes it.", style: ["default", "w-full"]);
                    view.Box(["self-center rounded-2xl bg-white p-3"], content: view => view.QR(["size-44"], value: RoomLink, size: 176, alt: "Link to this boat"));
                    view.Button([Button.SecondaryLg, "h-14 w-full rounded-full"], "Make this page the big screen", key: "stage", icon: "tv", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = app.SessionIdentity.Room, stage = 1 })));
                });
                return;
            }

            view.Column(["gap-3"], content: view =>
            {
                view.Button([Button.PrimaryLg, "h-16 w-full rounded-full text-lg"], "Each on their own screen", key: "room", icon: "link", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId() })));
                view.Button([Button.SecondaryLg, "h-16 w-full rounded-full text-lg"], "This page as the big screen", key: "stage", icon: "tv", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId(), stage = 1 })));
            });
        });

    private void SettingsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-md max-h-[88dvh] overflow-y-auto"], title: "Settings", description: "", open: _isSettings.Value, onOpenChange: async open => _isSettings.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Switch(value: !_isMuted.Value, label: "The captain's voice", key: "voice", onValueChange: async on => await MuteAsync(!on));
                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "When you hold the button, Deepgram turns your voice into words. It keeps neither the sound nor the words, and trains no AI on them.");
                    view.Text(["block"], "What you say or type goes as text to an AI from Anthropic, which answers as the captain. Anthropic may keep the text for 30 days, or for two years if it looks like abuse, and trains no AI on it. OpenAI checks the captain's answers before he says them, and keeps nothing.");
                    view.Text(["block"], "The captain speaks with an AI voice from Microsoft, which keeps none of his lines. Nothing you say is kept here or shown to the rest of the crew.");
                    view.Text(["block"], "Kept for you: the missions made from your wishes, and the logs of your dives, until you delete them or nobody opens them for 90 days. How much you used today is kept as well, also when you delete your data.");
                    view.Text(["block"], "Drawn with three.js, MIT License. Fonts: Chango by Fontstage, Nunito by Vernon Adams and others, SIL Open Font License.");
                });
                view.AlertDialog(title: "Delete your data?", description: "Your missions go for good, and the logs of your dives stop being yours. A log goes when nobody of its crew is left.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
