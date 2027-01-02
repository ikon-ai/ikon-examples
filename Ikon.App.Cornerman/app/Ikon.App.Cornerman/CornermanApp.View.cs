public partial class CornermanApp
{
    // The same colours as CORNERS in state.ts
    private static readonly string[] Colors = ["#2456E6", "#F0442E"];

    // MaxClients in ikon-config.development.toml. The next one lands in another instance of the room, with a ring of its own
    private const int RoomFor = 24;

    private const string RoundButton = "pointer-events-auto size-11 rounded-full p-0 shadow-md";

    // The browser's automatic volume control is off, so that a shout stays louder than a whisper. Echo cancellation is on, so that the
    // announcer is not heard as the coach
    private static readonly ClientAudioCaptureOptions Microphone = new() { AutoGainControl = false, EchoCancellation = true, NoiseSuppression = true };

    private static readonly Tactic[] Suggestions = [Tactic.GetBehind, Tactic.WaitAndCounter, Tactic.TireThemOut, Tactic.UseBelly, Tactic.UsePies, Tactic.WatchPies, Tactic.WatchRoll, Tactic.WatchBelly];

    private readonly ClientReactive<bool> _isTyping = new(false);
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isSettings = new(false);
    private readonly ClientReactive<bool> _isLocker = new(false);
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string> _coachDraft = new("");
    private readonly ClientReactive<Challenges> _challenges = new(new Challenges(0, 0));

    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-[#6B1A3F] text-foreground select-none"], content: view =>
        {
            if (_view.Value is not { } at || app.Clients[ReactiveScope.ClientId] is not { } client)
            {
                return;
            }

            var isStage = IsStage(client.Parameters);
            var isPhone = IsPhone(client.Parameters);
            var mine = at.Corners.Select((c, who) => (c, who)).Where(c => c.c.Client == client.SessionId).Select(c => c.who).ToList();
            var isMenu = _isTyping.Value || _isInviting.Value || _isSettings.Value || _isLocker.Value;
            var corners = at.Corners.Select(c => new HallNodes.CornerData(c.Fighter.Kind, c.Fighter.Name, c.Client == null ? "" : c.Coach, c.Client != null, [.. c.Fighter.Career.Plasters.Select(p => p.Spot)],
                c.Fighter.Career.Wins)).ToList();
            view.Ring(corners, mine.Count == 1 ? mine[0] : 0, mine, isStage ? "stage" : isPhone ? "phone" : "own", isMenu, PageOpenAsync);
            TopButtons(view, at.Phase, isStage, isPhone);

            if (at.Phase == Phase.Over)
            {
                Result(view, at, mine, isPhone);
            }
            else if (mine.Count > 0)
            {
                if (at.Phase == Phase.Corner)
                {
                    CornerTalkPanel(view, at, mine[^1], isPhone);
                }

                foreach (var who in mine)
                {
                    Shout(view, at, who, isAlone: mine.Count == 1);
                }
            }
            else if (!isStage)
            {
                Crowd(view, at);
            }

            if (isStage && at.Corners.Any(c => c.Client == null))
            {
                view.Column(["absolute bottom-6 right-6 items-center gap-3 rounded-3xl bg-background p-5"], key: "entrance", content: view =>
                {
                    view.QR(["size-48"], value: PhoneLink, size: 192, alt: "Join with a phone");
                    view.Text(["max-w-48 text-center text-lg font-bold leading-tight"], "Scan the code to coach a corner");
                });
            }

            if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-40 mx-auto max-w-md"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            LockerDialog(view, at);
            InviteDialog(view);
            SettingsDialog(view);
        });
    }

    private void TopButtons(UIView view, Phase phase, bool isStage, bool isPhone)
    {
        if (isPhone)
        {
            return;
        }

        view.Row([$"pointer-events-none absolute left-3 top-24 gap-2 lg:left-5 lg:top-5 lg:flex lg:flex-col {(phase == Phase.Corner ? "hidden" : "")}"], key: "menu", content: view =>
        {
            if (!isStage)
            {
                view.Button([Button.SecondaryMd, RoundButton], key: "locker", icon: "medal", ariaLabel: "Your fighter", tooltip: "Your fighter", onClick: OpenLockerAsync);
            }

            view.Button([Button.SecondaryMd, RoundButton], key: "invite", icon: "users", ariaLabel: "Play with friends", tooltip: "Play with friends", onClick: async () => _isInviting.Value = true);
            view.Button([Button.SecondaryMd, RoundButton], key: "settings", icon: "settings", ariaLabel: "Settings", tooltip: "Settings", onClick: async () => _isSettings.Value = true);
        });
    }

    /// <summary>The one big button: hold it and shout.</summary>
    private void Shout(UIView view, HallView at, int who, bool isAlone)
    {
        var isCorner = at.Phase == Phase.Corner;
        var place = isAlone ? "inset-x-0 mx-auto w-full max-w-[640px] px-2 min-[1200px]:max-w-[340px] min-[1200px]:px-0" : who == 0 ? "left-2 w-[calc(50%-12px)] max-w-[560px]" : "right-2 w-[calc(50%-12px)] max-w-[560px]";

        view.Row([$"absolute bottom-3 items-center gap-2 min-[1200px]:bottom-6 {place}"], key: $"shout-{who}", content: view =>
        {
            view.PushToTalkButton(["default", MicButton.States, $"h-20 min-w-0 flex-1 rounded-3xl bg-[{Colors[who]}] px-3 text-2xl font-heading text-white shadow-[0_6px_0_rgba(31,17,71,0.55)] hover:bg-[{Colors[who]}] active:translate-y-1 min-[1200px]:h-[84px]"],
                key: "talk", text: isCorner ? "Hold and talk" : "Hold and shout", permissionText: "Turn on the mic", permissionDeniedText: "Mic is blocked", holdReleaseDelayMs: 250, audioOptions: Microphone, spaceToTalk: isAlone,
                onCaptureStart: async _ => Aim(ReactiveScope.ClientId, who),
                onPermissionChanged: async args =>
                {
                    if (args.State == MediaPermissionState.Granted)
                    {
                        OpenEar(ReactiveScope.ClientId);
                    }
                });

            if (isAlone)
            {
                view.Button([Button.SecondaryMd, "size-14 shrink-0 rounded-full p-0 shadow-md"], key: "type", icon: _isTyping.Value ? "x" : "keyboard", ariaLabel: _isTyping.Value ? "Close the keyboard" : "Type instead", onClick: async () => _isTyping.Value = !_isTyping.Value);
            }
        });

        if (isAlone && _isTyping.Value)
        {
            view.Box(["absolute inset-x-2 bottom-28 mx-auto max-w-[620px]"], key: "typing", content: view =>
                view.TextField(["default", "h-14 rounded-2xl bg-background text-lg shadow-lg"], key: "words", placeholder: isCorner ? "Tell your fighter" : "Type what you shout", ariaLabel: "What you say to your fighter", maxLength: LongestAdvice, clearOnSubmit: true, autoFocus: true,
                    onSubmit: async words => Type(ReactiveScope.ClientId, words)));
        }
    }

    private void Aim(int client, int who)
    {
        if (OpenEar(client) is { } ear)
        {
            ear.Who = who;
        }
    }

    /// <summary>Typed words go the same way as spoken ones.</summary>
    private void Type(int client, string words)
    {
        var hall = HallOf(client);

        if (hall.CornerOf(client) is not { } corner || !words.Any(char.IsLetterOrDigit))
        {
            return;
        }

        // Only a recognizer mishears, so a typed "hi" is no pie
        foreach (var command in LexiconOf(corner.Language).Find(words, isWhole: false).Take(3))
        {
            Order(hall, corner.Who, command, words.EndsWith('!') ? 0.5 : 0);
        }

        Consider(hall, corner.Who, words.Trim());
    }

    /// <summary>The break: what was said, what is agreed, and things to say for somebody without a microphone.</summary>
    private void CornerTalkPanel(UIView view, HallView at, int who, bool isPhone)
    {
        var corner = at.Corners[who];
        var hall = HallOf(ReactiveScope.ClientId);

        view.Column([$"pointer-events-none absolute inset-x-2 mx-auto max-w-[640px] gap-2 {(_isTyping.Value ? "bottom-48" : "bottom-28 min-[1200px]:bottom-32")}"], key: "corner", content: view =>
        {
            // The big screen shows the fighter, the phone at least what it says
            if (isPhone && corner.Talk.LastOrDefault(t => !t.IsCoach) is { Words.Length: > 0 } answer)
            {
                view.Text(["mb-6 self-stretch rounded-3xl bg-background px-5 py-4 text-center text-2xl font-bold leading-snug"], answer.Words, key: "answer");
            }

            if (_hearing.Value is { Length: > 0 } hearing && corner.Talk is not [.., { IsCoach: true }])
            {
                view.Text(["self-center rounded-2xl bg-foreground/85 px-4 py-2 text-center text-lg font-semibold text-background"], hearing, key: "hearing");
            }
            else if (corner.Talk.LastOrDefault(t => t.IsCoach) is { Words.Length: > 0 } last)
            {
                view.Text(["self-center max-w-full truncate rounded-2xl bg-foreground/85 px-4 py-2 text-lg font-semibold text-background"], last.Words, key: "said");
            }

            if (corner.Agreed.Count > 0)
            {
                view.Row(["flex-wrap justify-center gap-2"], key: "agreed", content: view =>
                {
                    foreach (var tactic in corner.Agreed)
                    {
                        view.Row([$"items-center gap-2 rounded-2xl bg-[#FFD84D] px-4 py-2"], key: tactic.ToString(), content: view =>
                        {
                            view.Icon(["size-5"], name: "handshake");
                            view.Text(["font-heading text-xl"], Tactics.Words(tactic));
                        });
                    }
                });
            }

            view.Row(["pointer-events-auto flex-wrap justify-center gap-2"], key: "suggestions", content: view =>
            {
                // Once two things are agreed, that is enough for one round
                foreach (var tactic in Suggestions.Except(corner.Agreed).Take(corner.Agreed.Count > 1 ? 0 : 3))
                {
                    view.Button([Button.SecondaryMd, "h-11 rounded-full px-4 font-semibold shadow-md"], Tactics.Words(tactic), key: tactic.ToString(), onClick: async () => Suggest(hall, who, tactic));
                }

                view.Button([Button.PrimaryMd, "h-11 rounded-full px-5 shadow-md"], "Ring the bell", key: "bell", icon: "bell", onClick: async () => hall.With(b =>
                {
                    b.Skip();
                    return true;
                }));
            });
        });
    }

    private void Result(UIView view, HallView at, IReadOnlyList<int> mine, bool isPhone)
    {
        var winner = at.Corners[Math.Max(0, at.Winner)].Fighter.Name;
        var isWon = mine.Count == 1 && at.Winner == mine[0];

        view.Column(["pointer-events-none absolute inset-x-3 bottom-8 mx-auto max-w-5xl items-center gap-4", isPhone ? "top-0 justify-center" : ""], key: "result", content: view =>
        {
            view.Heading(["font-heading font-normal text-center text-6xl leading-none text-[#FFD84D] drop-shadow-[0_4px_0_#1F1147] md:text-8xl"], text: $"{winner} wins!", level: 1);

            if (mine.Count == 1 && at.Corners[mine[0]].Fighter is { } own)
            {
                view.Text(["rounded-2xl bg-foreground/80 px-4 py-2 text-center text-lg font-semibold text-background"], isWon ? $"A new medal for {own.Name}. That makes {own.Career.Wins}." : $"{own.Name} got a hug.");
            }

            view.Row(["pointer-events-auto flex-wrap justify-center gap-3"], content: view =>
            {
                view.Button([Button.PrimaryLg, "h-16 rounded-3xl px-9 font-heading text-2xl"], "Next bout", key: "again", icon: "bell", onClick: async () => Again());

                if (!isPhone)
                {
                    view.Button([Button.SecondaryLg, "h-16 rounded-3xl px-7 text-lg font-bold"], "Challenge a friend", key: "challenge", icon: "swords", onClick: OpenLockerAsync);
                }
            });
        });
    }

    private void Again()
    {
        var hall = HallOf(ReactiveScope.ClientId);

        // Two people may press at the same time
        if (hall.With(b => b.Phase == Phase.Over))
        {
            StartBout(hall);
        }
    }

    private void Crowd(UIView view, HallView at) =>
        view.Column(["absolute inset-x-3 bottom-4 mx-auto max-w-xl items-stretch gap-3"], key: "crowd", content: view =>
        {
            view.Text(["self-center rounded-2xl bg-foreground/80 px-4 py-2 font-semibold text-background"], "Both corners are taken. Cheer for somebody!");
            view.Row(["gap-3"], content: view =>
            {
                foreach (var who in new[] { 0, 1 })
                {
                    view.Button([Button.PrimaryLg, $"h-24 min-w-0 flex-1 truncate rounded-3xl bg-[{Colors[who]}] font-heading text-2xl text-white hover:bg-[{Colors[who]}] active:scale-95"], at.Corners[who].Fighter.Name, key: $"cheer-{who}", icon: "heart", ariaLabel: $"Cheer for {at.Corners[who].Fighter.Name}",
                        onClick: async () => Press(ReactiveScope.ClientId, new CoachInput { Corner = who, Command = -1 }));
                }
            });
        });

    private async Task OpenLockerAsync()
    {
        _nameDraft.Value = _coach.Value.Fighter.Name;
        _isLocker.Value = true;
        _challenges.Value = await ChallengesAsync(ReactiveScope.UserId, _coach.Value.Kind);
    }

    /// <summary>The fighters of a coach: who goes into the ring, what they are called, and what they have kept.</summary>
    private void LockerDialog(UIView view, HallView at) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-xl max-h-[88dvh] overflow-y-auto"], title: "Your fighter", description: "", open: _isLocker.Value, onOpenChange: async open => _isLocker.Value = open, content: view =>
        {
            var coach = _coach.Value;
            var fighter = coach.Fighter;
            var career = fighter.Career;

            view.Column(["gap-5"], content: view =>
            {
                view.Box(["grid grid-cols-5 gap-1.5 sm:gap-2"], key: "cast", content: view =>
                {
                    foreach (var creature in Cast.All)
                    {
                        view.Button([Button.GhostMd, "h-auto min-w-0 flex-col gap-1 rounded-2xl px-1 py-2", creature.Kind == coach.Kind ? "bg-[#FFD84D] hover:bg-[#FFD84D]" : "bg-muted"], key: creature.Kind, ariaLabel: $"{creature.Name} the {creature.Animal}", onClick: async () => await ChooseFighterAsync(creature.Kind), content: view =>
                        {
                            view.Image(["w-full max-w-[84px] object-contain"], src: $"/cast/{creature.Kind}.webp", alt: "");
                            view.Text(["max-w-full truncate text-xs font-bold sm:text-sm"], coach.FighterOf(creature.Kind).Name);
                        });
                    }
                });

                view.TextField(["default"], bind: _nameDraft, label: "Name", maxLength: Friendly.LongestName, clearOnSubmit: false, key: "name", onSubmit: async _ => await RenameFighterAsync());

                if (career.Bouts > 0)
                {
                    view.Row(["gap-3"], key: "numbers", content: view =>
                    {
                        Number(view, "Medals", career.Wins);
                        Number(view, "Bouts", career.Bouts);
                        Number(view, "Trust in you", (int)Math.Round(career.Trust * 100), "%");
                    });
                }

                if (career.Favourites.Any())
                {
                    view.Text(["font-semibold"], $"Best at the {string.Join(" and the ", career.Favourites.Select(Facts.Name))}");
                }

                if (career.Notes.Count > 0)
                {
                    view.Column(["gap-1"], key: "notes", content: view =>
                    {
                        view.Text(["text-sm font-semibold text-muted-foreground"], $"{fighter.Name} remembers");

                        foreach (var note in career.Notes.TakeLast(4))
                        {
                            view.Text([""], note);
                        }
                    });
                }

                if (fighter.Id.Length > 0)
                {
                    view.Column(["gap-1"], key: "share", content: view =>
                    {
                        view.CopyField(app.JoinUrl(new { vs = fighter.Id }), label: $"Dare a friend to beat {fighter.Name}", style: ["default", "w-full"]);
                        var (won, lost) = (_challenges.Value.Won, _challenges.Value.Lost);

                        if (won + lost > 0)
                        {
                            view.Text(["text-sm text-muted-foreground"], $"{fighter.Name} has won {won} of {won + lost} challenges");
                        }
                    });
                }

                if (at.Corners.Any(c => c.Client == ReactiveScope.ClientId && c.Fighter.Kind != coach.Kind))
                {
                    view.Button([Button.PrimaryLg, "rounded-2xl"], $"Start a bout with {fighter.Name}", key: "enter", icon: "bell", onClick: async () =>
                    {
                        _isLocker.Value = false;
                        StartBout(HallOf(ReactiveScope.ClientId));
                    });
                }
            });
        });

    private static void Number(UIView view, string label, int number, string unit = "") =>
        view.Column(["flex-1 items-center rounded-2xl bg-muted px-2 py-3"], key: label, content: view =>
        {
            view.Text(["font-heading text-3xl leading-none"], $"{number}{unit}");
            view.Text(["text-sm"], label);
        });

    private async Task ChooseFighterAsync(string kind)
    {
        _coach.Update(c => c with { Kind = kind });
        _nameDraft.Value = _coach.Value.Fighter.Name;
        await SaveCoachAsync(ReactiveScope.UserId, "kind");
        _challenges.Value = await ChallengesAsync(ReactiveScope.UserId, kind);
    }

    private async Task RenameFighterAsync()
    {
        var userId = ReactiveScope.UserId;
        var fighter = _coach.Value.Fighter;
        var name = await CheckedNameAsync(_nameDraft.Value);

        if (name.Length == 0 || name == fighter.Name)
        {
            return;
        }

        if (await _keeping.KeepAsync(userId, DateTimeOffset.UtcNow, () => SaveNameAsync(userId, fighter.Kind, name)) is not { } stored)
        {
            return;
        }

        Remember(userId, stored);
        var hall = HallOf(ReactiveScope.ClientId);

        foreach (var corner in hall.Corners.Where(c => c.UserId == userId && c.Fighter.Kind == stored.Kind))
        {
            corner.Fighter = corner.Fighter with { Name = stored.Name, Id = stored.Id };
        }

        Show(hall);
    }

    private async Task RenameCoachAsync()
    {
        var name = await CheckedNameAsync(_coachDraft.Value);
        _coach.Update(c => c with { Name = name });
        var hall = HallOf(ReactiveScope.ClientId);

        foreach (var corner in hall.Corners.Where(c => c.UserId == ReactiveScope.UserId))
        {
            corner.Coach = name;
        }

        Show(hall);
        await SaveCoachAsync(ReactiveScope.UserId, "name");
    }

    /// <summary>Others read and hear a name, so it is checked before anybody does.</summary>
    private async Task<string> CheckedNameAsync(string typed)
    {
        var name = Friendly.Name(typed);

        if (name.Length > 0 && await WhyNotAsync(ReactiveScope.UserId, Costly.Name) is { } reason)
        {
            throw new UserException(reason);
        }

        if (name.Length > 0 && !await IsFriendlyAsync(name, isName: true))
        {
            throw new UserException("That name can't be used. Try another one.");
        }

        return name;
    }

    private string PhoneLink => app.JoinUrl(new { room = app.SessionIdentity.Room, corner = 1 });

    private void InviteDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-md"], title: "Play with friends", description: "", open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                if (InRoom)
                {
                    if (_view.Value != null && ClientIds(_shared).Length >= RoomFor)
                    {
                        view.Text(["font-semibold"], $"This room is full. It holds {RoomFor} people, and whoever comes now gets another ring.");
                        return;
                    }

                    view.CopyField(app.JoinUrl(new { room = app.SessionIdentity.Room }), label: "The first friend gets the other corner. The rest cheer.", style: ["default", "w-full"]);
                    view.Box(["self-center rounded-2xl bg-white p-3"], content: view => view.QR(["size-44"], value: app.JoinUrl(new { room = app.SessionIdentity.Room }), size: 176, alt: "Link for a friend"));
                    return;
                }

                view.Button([Button.PrimaryLg, "h-16 w-full rounded-2xl text-lg"], "Each on their own screen", key: "room", icon: "link", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId() })));
                view.Button([Button.SecondaryLg, "h-16 w-full rounded-2xl text-lg"], "One big screen, phones to shout", key: "stage", icon: "tv", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId(), stage = 1 })));
                view.Button([Button.SecondaryLg, "h-16 w-full rounded-2xl text-lg"], "Two at this computer", key: "two", icon: "keyboard", onClick: async () => TakeBothCorners());
            }));

    /// <summary>Two people at one computer: the letters of the keyboard are for the blue corner, and the numbers for the red one.</summary>
    private void TakeBothCorners()
    {
        var client = ReactiveScope.ClientId;
        var hall = HallOf(client);
        var language = hall.CornerOf(client)?.Language ?? Languages.All[0];

        foreach (var corner in hall.Corners)
        {
            Sit(corner, client, ReactiveScope.UserId, language);
        }

        hall.Corners[1].Coach = "";
        _isInviting.Value = false;
        StartBout(hall);
    }

    private void SettingsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-md"], title: "Settings", description: "", open: _isSettings.Value, onOpenChange: async open => _isSettings.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                var corner = _view.Value?.Corners.FirstOrDefault(c => c.Client == ReactiveScope.ClientId);
                view.Select(triggerStyle: ["default"], label: "You shout in", options: [.. Languages.All.Select(l => new SelectOption(l.Code, l.Name))], value: (corner?.Language ?? LanguageOf(app.Clients[ReactiveScope.ClientId]!)).Code, onValueChange: async code => await ChooseLanguageAsync(code), key: "language");
                view.TextField(["default"], bind: _coachDraft, label: "Your name", placeholder: _coach.Value.Name, maxLength: Friendly.LongestName, clearOnSubmit: false, key: "coach", onSubmit: async _ => await RenameCoachAsync());
                view.Switch(value: !_coach.Value.IsMuted, label: "Voices", key: "voices", onValueChange: async on => await MuteAsync(!on));
                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "Deepgram turns your voice into words. It keeps neither the sound nor the words, and trains no AI on them.");
                    view.Text(["block"], "Your words go as text to an AI from Anthropic, which answers for your fighter. Anthropic may keep the text for 30 days, or for two years if it looks like abuse. OpenAI checks names, and what your fighter answers when others are watching, and keeps nothing.");
                    view.Text(["block"], "The fighters and the announcer speak with AI voices from Microsoft, which keeps none of the lines and trains no AI on them. Your fighter remembers what the two of you agreed on, until you delete it or stay away for 90 days.");
                    view.Text(["block"], "Drawn with three.js, MIT License. Letters: Bagel Fat One by Kyungwon Kim and JAMO, Rubik by Hubert and Fischer, SIL Open Font License.");
                });
                view.AlertDialog(title: "Delete your data?", description: "Your name, your fighters and everything they remember go for good. Links to them stop working.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync, key: "erase",
                    trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
