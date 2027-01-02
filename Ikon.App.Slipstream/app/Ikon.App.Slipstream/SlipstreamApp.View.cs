public partial class SlipstreamApp
{
    // The same colours as CAR_COLORS in track.ts
    private static readonly string[] Colors = ["#1D4B47", "#F4F1EA", "#6C5CE0", "#D9368B", "#2BB673", "#1FA6D9", "#F7B500", "#FF4B1F"];

    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground select-none"], content: view =>
        {
            if (_view.Value is not { } at || app.Clients[ReactiveScope.ClientId] is not { } client)
            {
                return;
            }

            var me = at.Heat.Of(client.SessionId);
            var isRacing = at.Heat.Phase == Phase.Racing;
            var screen = IsStage(client.Parameters) ? "stage" : DriverOf(client.Parameters) == Driver.Wheel ? "wheel" : "own";
            view.Race(at.Road.Track, at.Heat, client.SessionId, screen, _isInviting.Value || _isSettings.Value, PageOpenAsync);

            if (screen == "wheel")
            {
                Wheel(view, at, me);
            }
            else if (isRacing)
            {
                DuringRace(view, at, screen, me);
            }
            else
            {
                Lobby(view, at, screen, me);
            }

            if (_caption.Value is { Length: > 0 } caption && isRacing && screen != "wheel")
            {
                view.Box(["pointer-events-none absolute inset-x-3 bottom-48 flex justify-center", screen == "stage" ? "md:bottom-20" : "md:bottom-7"], key: "caption", content: view =>
                    view.Text(["max-w-sm lg:max-w-xl rounded-md bg-foreground/85 px-4 py-2 text-center text-base md:text-xl font-semibold leading-snug text-background"], caption));
            }

            if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-20 mx-auto max-w-md"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            InviteDialog(view, at, screen, me);
            SettingsDialog(view, at);
            ForgetDialog(view);
        });
    }

    private void DuringRace(UIView view, PaddockView at, string screen, Seat? me)
    {
        view.Row(["absolute right-3 top-3 md:right-5 md:top-5 items-center gap-2"], key: "race-buttons", content: view =>
        {
            if (me == null && screen == "own")
            {
                view.Text(["rounded-md bg-card px-3 py-2 text-sm font-semibold"], "All cars are taken. You get the next free one.");
            }

            view.Button([Button.SecondaryMd, "gap-2 rounded-md whitespace-nowrap max-md:size-11 max-md:p-0"], ariaLabel: "Race together", onClick: OpenBigScreenAsync, content: view =>
            {
                view.Icon(["size-5 shrink-0"], name: InRoom ? "qr-code" : "smartphone");
                view.Text(["max-md:hidden"], "Race together");
            });
            view.Button([Button.SecondaryMd, "size-11 rounded-md p-0"], icon: "settings", ariaLabel: "Settings", onClick: async () => _isSettings.Value = true);

            if (!InRoom || screen == "stage")
            {
                view.Button([Button.SecondaryMd, "size-11 rounded-md p-0"], icon: "x", ariaLabel: "End the race", onClick: async () => Stop(PaddockOf(ReactiveScope.ClientId)));
            }
        });
    }

    private void Lobby(UIView view, PaddockView at, string screen, Seat? me)
    {
        view.Row(["pointer-events-none absolute inset-x-0 top-0 items-start justify-between gap-3 p-4 md:p-7"], key: "top", content: view =>
        {
            view.Column(["gap-3"], content: view =>
            {
                view.Heading(["w-fit text-4xl md:text-7xl font-black leading-none tracking-tight text-white drop-shadow-[0_2px_16px_rgba(8,40,40,0.5)]"], text: "Slipstream", level: 1);

                if (at.Heat.Phase == Phase.Over)
                {
                    Results(view, at.Heat, me);
                }
                else if (InRoom)
                {
                    People(view, at.Heat, me);
                }
            });

            view.Column(["items-end gap-3"], content: view =>
            {
                view.Row(["pointer-events-auto gap-2"], content: view =>
                {
                    if (screen != "stage")
                    {
                        view.Button([Button.SecondaryMd, "rounded-md whitespace-nowrap max-md:px-3 [&_svg]:shrink-0"], "Race together", icon: "smartphone", onClick: OpenBigScreenAsync);
                    }

                    view.Button([Button.SecondaryMd, "size-11 rounded-md p-0"], icon: "settings", ariaLabel: "Settings", onClick: async () => _isSettings.Value = true);
                });

                if (screen == "stage")
                {
                    Entrance(view, at, me);
                }

                if (InRoom && at.Table.Count > 0)
                {
                    SeasonTable(view, at.Table);
                }
            });
        });

        view.Column(["pointer-events-none absolute inset-x-0 bottom-0 mx-auto w-full max-w-3xl gap-3 px-3 pb-3 md:pb-7"], key: "bottom", content: view =>
        {
            StartButton(view, at);
            view.Row(["-mx-3 gap-2 overflow-x-auto px-3 md:justify-center [scrollbar-width:none] pointer-events-auto"], key: "tracks", content: view =>
            {
                foreach (var track in ReadyTracks.All.Where(t => t.Id == at.Road.Track.Id).DefaultIfEmpty(at.Road.Track).Concat(ReadyTracks.All.Where(t => t.Id != at.Road.Track.Id)))
                {
                    TrackCard(view, track, isChosen: track.Id == at.Road.Track.Id);
                }
            });
            view.Composer(["default", "rounded-lg border-0 bg-card pointer-events-auto"], key: "wish", placeholder: at.IsDesigning ? "Building your track" : "Or say where you want to race", ariaLabel: "Where do you want to race?", busy: at.IsDesigning, maxRows: 3, spaceToTalk: false,
                onSubmit: WishAsync, onTalk: WishAsync);
        });
    }

    private void StartButton(UIView view, PaddockView at) =>
        view.Button([Button.PrimaryLg, "pointer-events-auto mx-auto h-14 rounded-lg px-10 text-xl font-extrabold shadow-lg"], at.Heat.Phase == Phase.Over ? "Race again" : "Start the race", key: "start", icon: "flag",
            disabled: HeatRules.WhyNotStart(at.Heat) != null, onClick: async () => Start(PaddockOf(ReactiveScope.ClientId)));

    private void TrackCard(UIView view, Track track, bool isChosen) =>
        view.Button([Button.SecondaryMd, "h-auto w-32 md:w-36 shrink-0 flex-col items-stretch gap-0 overflow-hidden rounded-lg p-0", isChosen ? "ring-4 ring-brand ring-inset" : ""], key: track.Id, ariaLabel: track.Name, disabled: _view.Value?.IsDesigning ?? false, onClick: () => GoToAsync(track), content: view =>
        {
            view.TrackMap(track);
            view.Text(["truncate px-2 py-1.5 text-sm font-bold"], track.Name);
        });

    private void Results(UIView view, Heat heat, Seat? me) =>
        view.Column(["w-64 md:w-80 overflow-hidden rounded-lg bg-card"], key: "results", content: view =>
        {
            var winner = heat.Results[0].Time;

            foreach (var result in heat.Results)
            {
                var isMe = me?.Number == result.Seat;
                view.Row(["items-center gap-2 px-3 py-1 text-sm md:text-base", isMe ? "bg-foreground text-background" : ""], key: $"result-{result.Seat}", content: view =>
                {
                    view.Text(["w-4 font-black tabular-nums"], $"{result.Place}");
                    Plate(view, result.Seat);
                    view.Text(["min-w-0 flex-1 truncate", result.IsPerson ? "font-bold" : "font-medium"], result.Name);
                    view.Text(["tabular-nums"], result.Time <= 0 ? "" : result.Place == 1 ? HeatRules.Show(result.Time) : $"+{(result.Time - winner).ToString("0.00", CultureInfo.InvariantCulture)}");
                });
            }
        });

    private void People(UIView view, Heat heat, Seat? me)
    {
        if (!heat.People.Any())
        {
            return;
        }

        view.Column(["w-fit gap-1 rounded-lg bg-card p-2"], key: "people", content: view =>
        {
            foreach (var seat in heat.People)
            {
                view.Row(["items-center gap-2 pr-2 font-bold"], key: $"seat-{seat.Number}", content: view =>
                {
                    Plate(view, seat.Number);
                    view.Text(["max-w-40 truncate"], seat.Name);
                    view.Icon(["size-4 shrink-0 text-muted-foreground"], name: seat.Driver == Driver.Wheel ? "smartphone" : "monitor");
                });
            }
        });
    }

    /// <summary>How people come to the big screen: with a phone as the wheel, with this screen's keys, or from far away.</summary>
    private void Entrance(UIView view, PaddockView at, Seat? me) =>
        view.Column(["pointer-events-auto w-60 items-center gap-3 rounded-lg bg-card p-4"], key: "entrance", content: view =>
        {
            view.QR(["size-48"], value: WheelLink, size: 192, alt: "Join with a phone");
            view.Text(["text-center font-bold leading-tight"], "Scan the code. Your phone becomes the wheel.");
            view.Button([Button.OutlineSm, "w-full rounded-md"], me == null ? "Drive with this keyboard" : "Leave the keyboard car", onClick: async () => DriveHere(me == null));
            view.Button([Button.GhostSm, "w-full rounded-md"], "Invite friends elsewhere", onClick: async () => _isInviting.Value = true);
        });

    private string WheelLink => app.JoinUrl(new { room = app.SessionIdentity.Room, wheel = 1 });

    private static void SeasonTable(UIView view, IReadOnlyList<Standing> table) =>
        view.Column(["w-60 overflow-hidden rounded-lg bg-foreground text-background max-md:hidden"], key: "season", content: view =>
        {
            view.Text(["px-3 pt-2 text-sm font-semibold opacity-80"], "Season");

            foreach (var (standing, i) in table.Take(8).Select((s, i) => (s, i)))
            {
                view.Row(["items-center gap-2 px-3 py-1 last:pb-2"], key: $"standing-{i}", content: view =>
                {
                    view.Text(["w-4 font-black tabular-nums"], $"{i + 1}");
                    view.Text(["min-w-0 flex-1 truncate font-bold"], standing.Name);
                    view.Text(["tabular-nums"], $"{standing.Points}");
                });
            }
        });

    /// <summary>A car's number on its colour.</summary>
    private static void Plate(UIView view, int seat) =>
        view.Box([$"flex h-6 w-7 shrink-0 items-center justify-center rounded-sm bg-[{Colors[seat]}]"], content: view =>
            view.Text(["text-sm font-black", seat is 1 or 4 or 5 or 6 ? "text-[#0B2523]" : "text-white"], $"{seat + 1}"));

    private void Wheel(UIView view, PaddockView at, Seat? me)
    {
        if (me == null)
        {
            view.Box(["absolute inset-x-4 top-1/3 rounded-lg bg-card p-5"], key: "full", content: view => view.Text(["text-center text-lg font-bold"], "All cars are taken. You get the next free one."));
            return;
        }

        if (at.Heat.Phase == Phase.Racing)
        {
            return;
        }

        view.Column(["absolute inset-x-4 inset-y-0 m-auto h-fit max-w-sm items-stretch gap-5 rounded-xl bg-card p-5"], key: "wheel-lobby", content: view =>
        {
            var last = at.Heat.Results.FirstOrDefault(r => r.Seat == me.Number);
            view.Row(["items-center justify-center gap-3"], content: view =>
            {
                Plate(view, me.Number);
                view.Text(["text-2xl font-black"], last == null ? me.Name : $"{me.Name}, place {last.Place}");
            });
            NameField(view, "[&_input]:text-center");
            StartButton(view, at);
            view.Row(["justify-center"], content: ForgetButton);
        });
    }

    private void NameField(UIView view, string style = "") =>
        view.Column(["gap-1.5"], key: "name", content: view =>
        {
            view.TextField(["default", style], bind: _nameDraft, label: "Your name, as the commentator says it", maxLength: HeatRules.LongestName, onSubmit: async _ => Rename(), clearOnSubmit: false, onBlur: async () => Rename(), invalid: _nameProblem.Value != null);

            if (_nameProblem.Value is { } problem)
            {
                view.Text(["text-sm font-semibold text-error-primary"], problem);
            }
        });

    private void InviteDialog(UIView view, PaddockView at, string screen, Seat? me) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "Race together", description: "", open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, content: view =>
            view.Column(["items-stretch gap-4"], content: view =>
            {
                if (screen == "stage")
                {
                    view.Column(["items-center gap-2"], content: view =>
                    {
                        view.Box(["rounded-lg bg-white p-3"], content: view => view.QR(["size-52"], value: WheelLink, size: 208, alt: "Join with a phone"));
                        view.Text(["font-bold"], "Scan the code. Your phone becomes the wheel.");
                    });
                }

                view.CopyField(app.JoinUrl(new { room = app.SessionIdentity.Room }), label: "For friends elsewhere, with the car on their own screen", style: ["default", "w-full"]);
            }));

    private void SettingsDialog(UIView view, PaddockView at) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "Settings", description: "", open: _isSettings.Value, onOpenChange: async open =>
        {
            Rename();
            _isSettings.Value = open;
        }, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                NameField(view);
                view.Select(triggerStyle: ["default"], label: "The commentator speaks", options: [.. Languages.All.Select(l => new SelectOption(l.Code, l.Name))], value: at.Language, onValueChange: async code => await ChooseLanguageAsync(code), key: "language");
                view.Switch(value: !_habits.Value.IsMuted, label: "Hear the commentator", key: "voice", onValueChange: async on => await MuteAsync(!on));
                view.CopyField(app.JoinUrl(new { track = at.Road.Track.Id }), label: at.Best is { IsForEverybody: true } best ? $"Link to {at.Road.Track.Name}. The best lap is {HeatRules.Show(best.Time)}, by {best.Name}" : $"Link to {at.Road.Track.Name}", style: ["default", "w-full"]);
                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "The commentator is an AI voice. It only talks about what happened in the race. Your name, results and best laps are kept for it, and everybody can race your best lap, but not one from a room with friends. What you haven't used for 90 days is deleted.");
                    ForgetButton(view);
                    view.Text(["block"], "Drawn with three.js, MIT License. Letters: Saira by Omnibus-Type, SIL Open Font License.");
                });
            }));

    private void ForgetButton(UIView view) => view.Button([Button.OutlineErrorSm, "w-fit rounded-md"], "Delete my data", key: "forget", onClick: async () =>
    {
        _isSettings.Value = false;
        _isForgetting.Value = true;
    });

    private void ForgetDialog(UIView view) =>
        view.AlertDialog(open: _isForgetting.Value, onOpenChange: async open => _isForgetting.Value = open, title: "Delete your data?", description: "Your name, laps, results and the tracks you made are deleted, and links to those tracks stop working. This can't be undone.",
            cancelLabel: "Keep it", actionLabel: "Delete", actionStyle: [Button.ErrorMd], onAction: ForgetMeAsync);
}
