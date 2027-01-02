public partial class DetourApp
{
    private static readonly string[] Themes = ["Something about the sea", "A ghost story", "Animals of the city", "Places to eat"];

    // A street sign: enamel, with a white line just inside its edge
    private const string Sign = "rounded-2xl bg-card text-card-foreground shadow-lg outline-2 -outline-offset-6 outline-white/85";
    // On a phone it stays above the small map and the round buttons
    private const string Bubble = "self-center mb-[8.5rem] md:mb-0 rounded-2xl bg-background px-4 py-2 text-center text-base text-balance shadow-lg";
    private const string RoundButton = "size-11 rounded-full bg-card text-card-foreground shadow-md";

    private readonly ClientReactive<bool> _isChoosing = new(false);
    private readonly ClientReactive<bool> _isInviting = new(false);

    private void Render(UIView view)
    {
        if (Room.Length == 0)
        {
            return;
        }

        var run = _run.Value;

        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            view.CityRide(ReactiveScope.ClientId, _placement.Value, _riders.Value, run, _city, _quiet.Value);

            view.Column(["absolute inset-x-0 top-0 gap-2 p-3 md:p-5 pointer-events-none"], key: "top", content: view =>
            {
                view.Row(["items-start justify-between gap-3"], key: "bar", content: view =>
                {
                    ClueSign(view, run);
                    Actions(view);
                });

                if (_problem.Value is { } problem)
                {
                    view.Box(["max-w-md pointer-events-auto"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
                }
            });

            if (run.IsDone)
            {
                Finished(view, run);
            }

            view.Column(["absolute inset-x-0 bottom-0 mx-auto w-full max-w-md gap-2 px-3 pb-3 md:pb-5 pointer-events-none"], key: "bottom", content: view =>
            {
                if (_said.Value is { Length: > 0 } said && said != run.Clue?.Riddle && (run.Help == 0 || said != run.Clue?.Hint))
                {
                    view.Text([Bubble], key: "said", text: said);
                }
                else if (_isWriting.Value)
                {
                    view.Text([Bubble, "motion-[0:opacity-100,50:opacity-60,100:opacity-100] motion-duration-1600ms motion-loop"], key: "writing", text: "Writing a hunt");
                }

                view.Composer(["default", "rounded-full bg-card shadow-lg pointer-events-auto"], key: "ask", placeholder: "Ask the guide", ariaLabel: "Ask the guide",
                    maxRows: 2, spaceToTalk: false, onSubmit: AskAsync, onTalk: AskAsync);
            });

            ShareDialog(view);
        });
    }

    private void ClueSign(UIView view, Run run)
    {
        if (run.Clue is not { } clue)
        {
            view.Box([]);
            return;
        }

        view.Column([Sign, "min-w-0 max-w-lg flex-1 gap-2 px-5 py-4 md:px-6 md:py-5 pointer-events-auto motion-[0:opacity-0_-translate-y-3,100:opacity-100_translate-y-0] motion-duration-400ms"], key: $"clue-{run.Number}-{run.Found.Count}", content: view =>
        {
            view.Heading(["text-lg leading-snug font-semibold text-pretty md:text-2xl md:leading-snug"], text: clue.Riddle, level: 1);

            if (run.Help > 0)
            {
                view.Text(["block text-base leading-snug text-[#FFC24B]"], key: "hint", text: clue.Hint);
            }

            view.Row(["items-center gap-3 text-base text-muted-foreground"], key: "state", content: view =>
            {
                view.Text(["tabular-nums"], $"{run.Found.Count + 1} of {run.Hunt.Clues.Count}");
                view.HuntClock(run.Number, run.Began is { } began ? (DateTimeOffset.UtcNow - began).TotalSeconds + run.Helps * Rules.HelpCosts : null);

                if (run.ToBeat is { } best)
                {
                    view.Text([], $"Beat {Rules.Clock(best)}");
                }

                view.Button([Button.GhostSm, "ml-auto -my-1 text-[#FFC24B]"], $"Hint +{Rules.HelpCosts} s", key: "help", disabled: Rules.WhyNotHelp(run) != null, disabledReason: Rules.WhyNotHelp(run), onClick: async () => AskForHelp());
            });
        });
    }

    private void Actions(UIView view) =>
        view.Column(["shrink-0 gap-2 md:flex-row pointer-events-auto"], key: "actions", content: view =>
        {
            view.Popover(align: Align.End, key: "friends", open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, contentStyle: ["w-72 rounded-2xl bg-card p-4 text-card-foreground shadow-xl"],
                trigger: view => view.Button([Button.GhostMd, Button.Icon, RoundButton], icon: "user-plus", ariaLabel: "Friends"),
                content: Friends);
            view.Popover(align: Align.End, key: "hunts", open: _isChoosing.Value, onOpenChange: async open => _isChoosing.Value = open, contentStyle: ["w-80 max-w-[calc(100vw-1.5rem)] rounded-2xl bg-card p-4 text-card-foreground shadow-xl"],
                trigger: view => view.Button([Button.GhostMd, Button.Icon, RoundButton], icon: "signpost", ariaLabel: "Hunts"),
                content: Hunts);
            view.Button([Button.GhostMd, Button.Icon, RoundButton], key: "sound", icon: _quiet.Value ? "volume-x" : "volume-2", ariaLabel: _quiet.Value ? "Turn the sound on" : "Turn the sound off", onClick: async () => _quiet.Value = !_quiet.Value);
        });

    private void Friends(UIView view)
    {
        var link = app.JoinUrl(new { room = Room });

        view.Column(["gap-4"], content: view =>
        {
            // On a phone this covers the place where the page shows what went wrong
            if (_problem.Value is { } problem)
            {
                view.Alert(problem, tone: SemanticTone.Error, key: "problem", onDismiss: async () => _problem.Value = null);
            }

            view.Box(["self-center rounded-xl bg-white p-2"], content: view => view.QR(["size-36"], value: link, size: 144, alt: "Friends join with this code"));
            view.CopyField(link, clamp: true, label: "Friends join with this link");
            view.Row(["items-end gap-2"], content: view =>
            {
                view.TextField(["default", "min-w-0 flex-1"], label: "Your name", bind: _nameDraft, maxLength: Rules.LongestName, onSubmit: _ => RenameAsync());
                view.Button([Button.SecondaryMd], "Save", onClick: RenameAsync);
            });
            view.Row(["flex-wrap gap-2"], key: "riders", content: view =>
            {
                foreach (var rider in _riders.Value)
                {
                    view.Text([$"rounded-full px-3 py-1 text-sm font-semibold text-background bg-[{rider.Hex}]"], key: $"{rider.Id}", text: rider.Name);
                }
            });
            view.Column(["gap-2 border-t border-border pt-3"], key: "data", content: view =>
            {
                view.Text(["block text-xs text-muted-foreground"], "What you say or write goes to AI services that answer and check it.");
                view.Button([Button.OutlineErrorSm, "w-fit rounded-full"], "Delete my data", onClick: async () =>
                {
                    _isInviting.Value = false;
                    _isForgetting.Value = true;
                });
            });
        });
    }

    private void Hunts(UIView view) =>
        view.Column(["gap-4"], content: view =>
        {
            view.Heading(["text-lg font-semibold"], text: "New hunt", level: 2);
            ThemeButtons(view);

            if (_hunts.Value.Count > 0)
            {
                view.Heading(["text-lg font-semibold"], text: "Ride again", level: 2);
                view.ScrollArea(rootStyle: ["max-h-64"], content: view => view.Column(["gap-1"], content: view =>
                {
                    foreach (var ridden in _hunts.Value)
                    {
                        view.Row(["items-center gap-2"], key: ridden.Hunt.Id, content: view =>
                        {
                            view.Button([Button.GhostSm, "min-w-0 flex-1 justify-start"], ridden.Hunt.Title, onClick: async () =>
                            {
                                await RideAgainAsync(ridden);
                                _isChoosing.Value = false;
                            });
                            view.Text(["tabular-nums text-muted-foreground"], Rules.Clock(ridden.Best));
                            view.Button([Button.GhostSm], icon: "share-2", ariaLabel: $"Share {ridden.Hunt.Title}", onClick: () => ShareAsync(ridden));
                            view.Button([Button.GhostSm], icon: "x", ariaLabel: $"Remove {ridden.Hunt.Title}", onClick: async () => Remove(ridden));
                        });
                    }
                }));
            }

            view.Text(["block text-xs text-muted-foreground"], key: "credits", text: "Map: © OpenStreetMap contributors (ODbL) and City of Helsinki open data (CC BY 4.0). The AI makes up the clues. Mind the real traffic.");
        });

    private void ThemeButtons(UIView view) =>
        view.Row(["flex-wrap gap-2"], key: "themes", content: view =>
        {
            foreach (var theme in Themes)
            {
                view.Button([Button.SecondarySm, "rounded-full"], theme, key: theme, disabled: WhyNotWrite(ReactiveScope.UserId) != null, disabledReason: WhyNotWrite(ReactiveScope.UserId), onClick: async () =>
                {
                    await KnowAsync(ReactiveScope.UserId);
                    WriteHunt(theme);
                    _isChoosing.Value = false;
                });
            }
        });

    private void Finished(UIView view, Run run)
    {
        var seconds = run.Seconds ?? 0;
        var ridden = _hunts.Value.Find(h => h.Hunt.Id == run.Hunt.Id) ?? new Ridden(run.Hunt, seconds);

        view.Column([Sign, "absolute top-3 left-3 right-[4.25rem] md:top-20 md:inset-x-0 md:mx-auto max-w-md gap-3 px-5 py-4 md:gap-4 md:px-6 md:py-6 pointer-events-auto motion-[0:opacity-0_scale-95,100:opacity-100_scale-100] motion-duration-400ms"], key: $"done-{run.Number}", content: view =>
        {
            view.Column(["gap-0"], content: view =>
            {
                view.Text(["block text-base text-muted-foreground"], run.Hunt.Title);
                view.Heading(["text-6xl font-bold tabular-nums"], text: Rules.Clock(seconds), level: 1);

                if (run.ToBeat is { } best)
                {
                    view.Text(["block text-lg text-[#FFC24B]"], seconds < best ? $"{Math.Max(1, Math.Round(best - seconds))} s faster than the time to beat" : $"The time to beat is still {Rules.Clock(best)}");
                }
            });

            // On a phone the city stays in view
            view.Column(["hidden gap-1.5 md:flex"], key: "found", content: view =>
            {
                foreach (var found in run.Found)
                {
                    var rider = _riders.Value.Find(r => r.Id == found.Rider);
                    view.Row(["items-center gap-2 text-base"], key: found.PlaceId, content: view =>
                    {
                        view.Box([$"size-3 shrink-0 rounded-full bg-[{rider?.Hex ?? "#FFFFFF"}]"]);
                        view.Text(["min-w-0 flex-1"], _city.Find(found.PlaceId)!.Name);
                        view.Text(["tabular-nums text-muted-foreground"], Rules.Clock(found.Seconds));
                    });
                }
            });

            view.Button([Button.PrimaryLg, "w-full"], "Share this hunt", key: "share", onClick: () => ShareAsync(ridden));
            ThemeButtons(view);
        });
    }

    private void ShareDialog(UIView view)
    {
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "Share this hunt", description: "Whoever opens the link rides the same hunt against your time.", open: _link.Value != null, onOpenChange: async open => _link.Value = open ? _link.Value : null, content: view =>
        {
            if (_link.Value is { } link)
            {
                view.Column(["gap-3"], content: view =>
                {
                    view.CopyField(app.JoinUrl(new { ride = link }), label: "Link");
                    view.Text(["block text-sm text-muted-foreground"], "A hunt that nobody opens for 90 days is deleted.");
                    view.OnlyHumansAct(view => view.Button([Button.OutlineErrorSm, "w-fit rounded-full"], "Stop sharing", onClick: StopSharingAsync));
                });
            }
        });

        // An agent may ride along, but deleting somebody's data is that person's own decision
        view.OnlyHumansAct(view =>
            view.AlertDialog(open: _isForgetting.Value, onOpenChange: async open => _isForgetting.Value = open, title: "Delete your data?", description: "Your name and the hunts you shared are deleted, and links to those hunts stop working. This can't be undone.",
                cancelLabel: "Keep it", actionLabel: "Delete", actionStyle: [Button.ErrorMd], onAction: ForgetMeAsync));
    }
}
