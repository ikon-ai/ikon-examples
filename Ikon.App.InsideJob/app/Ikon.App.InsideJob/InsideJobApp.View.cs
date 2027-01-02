public partial class InsideJobApp
{
    private enum Menu
    {
        None,
        Friends,
        Buildings,
        Phone,
    }

    private static readonly string[] Wishes = ["A chocolate factory", "A lighthouse", "A space museum", "A castle library"];
    private static readonly string[] Excuses = ["I'm the new cleaner.", "I'm from the night inspection.", "I'm looking for my cat."];

    private const string Paper = "rounded-3xl bg-card text-card-foreground shadow-xl";
    private const string RoundButton = "size-11 shrink-0 rounded-full bg-card text-card-foreground shadow-lg";
    private const string ComeIn = "motion-[0:opacity-0_translate-y-4,100:opacity-100_translate-y-0] motion-duration-300ms";

    private readonly ClientReactive<Menu> _menu = new(Menu.None);
    private readonly ClientReactive<int> _callee = new(-1);
    private readonly ClientReactive<string?> _heard = new(null);
    private readonly ClientReactive<bool> _isCalling = new(false);
    private readonly ConcurrentDictionary<string, string> _drawn = new();

    private void Render(UIView view)
    {
        if (Room.Length == 0 || _people.Value.Find(p => p.Id == ReactiveScope.ClientId) is not { } me)
        {
            return;
        }

        var scene = _scene.Value;
        var watched = _watching.Value ?? (scene.IsOver ? scene.Replay : null);

        view.Box(["relative h-dvh w-full overflow-hidden bg-[#121A33] text-foreground"], content: view =>
        {
            if (watched != null || me.Role == Role.Sneaker)
            {
                var isPaused = _menu.Value != Menu.None && _people.Value.Count == 1;
                view.JobScene(watched == null ? scene.Number : -1, Drawn(watched?.Blueprint ?? scene.Blueprint), scene, me.Role, _quiet.Value, isPaused, watched);
            }

            if (watched != null)
            {
                TopBar(view, view => view.Box([]));
                Ending(view, scene, watched, isShared: _watching.Value != null, me);
            }
            else if (me.Role == Role.Sneaker)
            {
                TopBar(view, view => TaskCard(view, scene));
                Whispered(view, scene);

                if (scene.Talk is { } talk)
                {
                    TalkPanel(view, scene, talk);
                }
                else if (_people.Value.Count == 1)
                {
                    PhoneButton(view, scene);
                }
            }
            else
            {
                CrewPage(view, scene, me);
            }

            Dialogs(view);
        });
    }

    /// <summary>A building as the browser draws it. It never changes, so it is written once.</summary>
    private string Drawn(Blueprint blueprint) => _drawn.GetOrAdd(blueprint.Id, _ => JobNodes.ToJson(new Plan(blueprint)));

    private void TopBar(UIView view, Action<UIView> left) =>
        view.Column(["absolute inset-x-0 top-0 z-20 gap-2 p-3 md:p-5 pointer-events-none"], key: "top", content: view =>
        {
            view.Row(["items-start justify-between gap-3"], key: "bar", content: view =>
            {
                left(view);
                Actions(view);
            });
            Problem(view);
        });

    private void Problem(UIView view)
    {
        if (_problem.Value is { } problem)
        {
            view.Box(["max-w-md pointer-events-auto"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
        }
    }

    private void Actions(UIView view) =>
        view.Row(["shrink-0 flex-wrap justify-end gap-2 pointer-events-auto"], key: "actions", content: view =>
        {
            view.Button([Button.GhostMd, Button.Icon, RoundButton], key: "friends", icon: "user-plus", ariaLabel: "Friends", onClick: async () => _menu.Value = Menu.Friends);
            view.Button([Button.GhostMd, Button.Icon, RoundButton], key: "buildings", icon: "building-2", ariaLabel: "Buildings", onClick: async () => _menu.Value = Menu.Buildings);
            view.Button([Button.GhostMd, Button.Icon, RoundButton], key: "sound", icon: _quiet.Value ? "volume-x" : "volume-2", ariaLabel: _quiet.Value ? "Sound on" : "Sound off", onClick: async () => _quiet.Value = !_quiet.Value);
        });

    // ---------- the sneaker ----------

    private static void TaskCard(UIView view, Scene scene) =>
        view.Column([Paper, "min-w-0 max-w-sm gap-0.5 px-4 py-3 pointer-events-auto", ComeIn], key: $"task-{scene.Number}-{scene.IsGoalMet}", content: view =>
        {
            view.Heading(["text-base leading-snug font-semibold text-balance md:text-lg"], text: scene.IsGoalMet ? "Now get back to your bicycle" : scene.Blueprint.Task, level: 1);

            if (!scene.HasBegun)
            {
                view.Text(["block text-sm leading-snug text-muted-foreground"], key: "story", text: scene.Blueprint.Story);
            }
            else if (scene.TimesWalkedOut is > 0 and < Feel.WalksToTheDoor)
            {
                var left = Feel.WalksToTheDoor - scene.TimesWalkedOut;
                view.Text(["block text-sm text-muted-foreground"], key: "left", text: left == 1 ? "Last try tonight" : $"{left} tries left tonight");
            }
        });

    private static void Whispered(UIView view, Scene scene)
    {
        if (scene.Whisper is { } whisper)
        {
            view.Row(["absolute inset-x-3 top-28 z-10 mx-auto w-fit max-w-md items-center gap-2 rounded-full bg-foreground px-4 py-2 text-base text-background shadow-xl", ComeIn], key: $"whisper-{whisper.Number}", content: view =>
            {
                view.Icon(["size-4 shrink-0"], name: "ear");
                view.Text(["font-semibold"], whisper.From);
                view.Text(["min-w-0"], whisper.Words);
            });
        }
    }

    private void TalkPanel(UIView view, Scene scene, Talk talk)
    {
        var card = scene.Blueprint.Guards[talk.Guard];
        var said = talk.Lines.LastOrDefault(l => !l.IsGuard);
        var asked = talk.Lines.Last(l => l.IsGuard);

        view.Column([Paper, "absolute inset-x-3 bottom-3 z-20 mx-auto max-w-xl gap-3 p-4 md:bottom-6 md:p-5", ComeIn], key: $"talk-{scene.Number}-{talk.Guard}", content: view =>
        {
            view.Row(["items-center gap-2"], key: "who", content: view =>
            {
                view.Box([$"size-3 shrink-0 rounded-full bg-[{card.Coat}]"]);
                view.Text(["text-base font-semibold"], card.Name);

                if (said != null)
                {
                    view.Text(["min-w-0 flex-1 truncate text-sm text-muted-foreground"], key: "said", text: $"You: {said.Words}");
                }
            });

            if (talk.IsThinking)
            {
                view.Text(["block text-xl font-medium text-muted-foreground motion-[0:opacity-100,50:opacity-40,100:opacity-100] motion-duration-1200ms motion-loop"], key: "thinks", text: $"{card.Name} thinks about it");
            }
            else
            {
                view.Text(["block text-xl leading-snug font-medium text-pretty md:text-2xl md:leading-snug", ComeIn], key: $"line-{talk.Lines.Count}", text: asked.Words);
            }

            if (talk.Ending != null)
            {
                view.Text([$"block text-base font-semibold {(talk.Ending == Outcome.LetGo ? "text-[#0F7B5A]" : "text-[#B23A2E]")}"], key: "ending", text: talk.Ending == Outcome.LetGo ? "You may go on" : "To the door");
                return;
            }

            view.Composer(["default", "rounded-full bg-white shadow-none"], key: "say", placeholder: "Talk your way out", ariaLabel: $"Say something to {card.Name}", maxRows: 2, busy: talk.IsThinking, onSubmit: AnswerAsync, onTalk: AnswerAsync);

            view.Row(["flex-wrap items-center gap-2"], key: "ways", content: view =>
            {
                if (said == null)
                {
                    foreach (var excuse in Excuses)
                    {
                        view.Button([Button.SecondarySm, "rounded-full"], excuse, key: excuse, disabled: talk.IsThinking, onClick: () => AnswerAsync(excuse));
                    }
                }

                view.Button([Button.GhostSm, "ml-auto rounded-full text-[#B23A2E]"], "Run", key: "run", icon: "footprints", onClick: async () => Bolt());
            });
        });
    }

    private void Bolt()
    {
        lock (_gate)
        {
            if (ReactiveScope.ClientId == Sneaker)
            {
                _job.Bolt();
                _scene.Value = _scene.Value with { Talk = null };
            }
        }
    }

    /// <summary>Somebody without a crew can ring the guards too.</summary>
    private void PhoneButton(UIView view, Scene scene) =>
        view.Box(["absolute bottom-5 left-3 z-10 md:left-5"], key: "phone", content: view =>
            view.Button([Button.GhostMd, "size-13 gap-2 md:h-11 md:w-auto rounded-full bg-card px-0 md:px-4 text-card-foreground shadow-lg"], ariaLabel: "Ring a guard", disabled: !scene.HasBegun, disabledReason: "Set off first.", onClick: async () => _menu.Value = Menu.Phone, content: view =>
            {
                view.Icon(["size-5"], name: "phone");
                view.Text(["hidden md:inline"], "Ring a guard");
            }));

    // ---------- the crew ----------

    private void CrewPage(UIView view, Scene scene, Person me) =>
        view.Column(["absolute inset-0 md:flex-row"], key: "crew", content: view =>
        {
            var hasMap = me.Role.HasFlag(Role.Map) || me.Role.HasFlag(Role.Hands);

            if (hasMap)
            {
                view.Box(["relative min-h-0 flex-1"], key: "map", content: view => view.JobMap(scene.Number, Drawn(scene.Blueprint), me.Role, _quiet.Value));
            }
            else
            {
                Airwaves(view, scene);
            }

            view.Column([$"min-h-0 gap-3 bg-card p-4 md:h-full md:p-6 {(hasMap ? "max-h-[48%] shrink-0" : "h-[62%] shrink-0")} rounded-t-3xl md:max-h-none md:w-[24rem] md:rounded-none"], key: "side", content: view =>
            {
                view.Column(["shrink-0 gap-0.5"], key: "role", content: view =>
                {
                    view.Heading(["text-xl font-semibold"], text: TitleOf(me.Role), level: 1);
                    view.Text(["block text-sm leading-snug text-muted-foreground"], key: "help", text: HelpOf(me.Role, NameOfSneaker()));
                });

                if (me.Role.HasFlag(Role.Radio))
                {
                    RadioLines(view, scene);
                }

                view.Box([me.Role.HasFlag(Role.Radio) ? "hidden" : "hidden md:block flex-1"], key: "space");
                CrewTalk(view, scene);
            });

            view.Column(["absolute inset-x-0 top-0 gap-2 p-3 md:right-[24rem] md:p-5 pointer-events-none"], key: "top", content: view =>
            {
                view.Row(["flex-wrap justify-between gap-3"], key: "bar", content: view =>
                {
                    view.Box([]);
                    Actions(view);
                });
                Problem(view);
            });
        });

    private static string TitleOf(Role role) => role switch
    {
        Role.Map => "You have the plan",
        Role.Radio => "You hear the radio",
        Role.Hands => "You work the house",
        Role.Radio | Role.Hands => "Radio and switches",
        _ => "You are the crew",
    };

    private static string HelpOf(Role role, string sneaker) => role switch
    {
        Role.Map => $"Only you see where the guards go. Tell {sneaker}, or tap a place to point at it.",
        Role.Radio => $"Only you hear the guards. Tell {sneaker} what they know.",
        Role.Hands => "Tap a room for its lights, a lock to open it, and the lift to ring it.",
        Role.Radio | Role.Hands => "You hear the guards. Tap a room for its lights, a lock or the lift.",
        _ => $"Guide {sneaker}. Tap a room for its lights, a lock or the lift, and hold to point.",
    };

    private string NameOfSneaker() => _people.Value.Find(p => p.Role == Role.Sneaker)?.Name ?? "the sneaker";

    private void RadioLines(UIView view, Scene scene) =>
        view.ScrollArea(rootStyle: ["min-h-0 flex-1"], autoScroll: true, key: "radio", content: view =>
            view.Column(["gap-2.5"], content: view =>
            {
                if (scene.Radio.IsEmpty)
                {
                    view.Text(["block text-base text-muted-foreground"], key: "quiet", text: "The radio is quiet.");
                }

                foreach (var line in scene.Radio)
                {
                    view.Row(["items-baseline gap-2 text-base leading-snug", ComeIn], key: $"{line.Number}", content: view =>
                    {
                        view.Box([$"size-2.5 shrink-0 rounded-full bg-[{line.Coat}]"]);
                        view.Text(["shrink-0 font-semibold"], line.Guard);
                        view.Text(["min-w-0"], line.Words);
                    });
                }
            }));

    /// <summary>Who only listens sees the last voice on the air, in the colour of its guard.</summary>
    private static void Airwaves(UIView view, Scene scene)
    {
        const int Bars = 27;
        var last = scene.Radio.LastOrDefault();

        view.Row(["min-h-0 flex-1 items-center justify-center gap-1.5 bg-[#16244A] px-6 pt-14 md:gap-2.5"], key: "air", content: view =>
        {
            for (var i = 0; i < Bars; i++)
            {
                // Two waves that never meet look like a voice, and the middle speaks loudest
                var tall = 0.2 + 0.8 * Math.Abs(Math.Sin(i * 1.7) * Math.Cos(i * 0.6)) * (1 - Math.Abs(i - Bars / 2) / (Bars * 0.7));
                view.Box([$"h-[{tall * 70:0}%] w-1.5 rounded-full bg-[{last?.Coat ?? "#4E6CB0"}] md:w-2.5", $"motion-[0:scale-y-10,30:scale-y-100,60:scale-y-40,100:scale-y-100] motion-duration-{420 + i * 37 % 260}ms motion-loop-4 motion-reduce:motion-none"], key: $"{last?.Number}-{i}");
            }
        });
    }

    /// <summary>One bar for talking to the sneaker and for ringing a guard.</summary>
    private void CrewTalk(UIView view, Scene scene) =>
        view.Column(["shrink-0 gap-2.5"], key: "talk", content: view =>
        {
            if (_heard.Value is { } heard)
            {
                view.Text(["block rounded-2xl bg-muted px-4 py-2.5 text-base leading-snug", ComeIn], key: "heard", text: heard);
            }

            CalleePicker(view, scene, withSneaker: true);
            CallBar(view, scene);
        });

    private void CalleePicker(UIView view, Scene scene, bool withSneaker) =>
        view.ToggleGroupSingle(["flex flex-wrap gap-2"], key: "callee", value: $"{Crew.Callee(_callee.Value, scene.Blueprint.Guards.Count)}", ariaLabel: "Who to talk to", onValueChange: async value => _callee.Value = int.TryParse(value, out var guard) ? guard : withSneaker ? -1 : 0, content: view =>
        {
            const string Item = "h-9 rounded-full bg-muted px-3.5 text-sm font-medium data-[state=on]:bg-foreground data-[state=on]:text-background";

            if (withSneaker)
            {
                view.ToggleGroupItem([Item], value: "-1", key: "sneaker", content: view => view.Text([], $"Tell {NameOfSneaker()}"));
            }

            foreach (var (guard, i) in scene.Blueprint.Guards.Select((g, i) => (g, i)))
            {
                view.ToggleGroupItem([Item], value: $"{i}", key: $"guard-{i}", content: view => view.Text([], $"Ring {guard.Name}"));
            }
        });

    private void CallBar(UIView view, Scene scene)
    {
        var callee = Crew.Callee(_callee.Value, scene.Blueprint.Guards.Count) is >= 0 and var number ? scene.Blueprint.Guards[number] : null;
        view.Composer(["default", "rounded-full bg-white shadow-none"], key: "call", placeholder: _isCalling.Value ? "Ringing" : callee != null ? $"Pretend to be somebody" : "Say what you see", ariaLabel: callee != null ? $"Say something to {callee.Name}" : "Say something to the sneaker", maxRows: 2, busy: _isCalling.Value, onSubmit: SendAsync, onTalk: SendAsync);
    }

    private async Task SendAsync(string words)
    {
        if (_isCalling.Value)
        {
            return;
        }

        _isCalling.Value = true;

        try
        {
            // A guard who was chosen in another building may not be in this one
            var callee = Crew.Callee(_callee.Value, _scene.Value.Blueprint.Guards.Count);

            if (callee < 0)
            {
                await WhisperAsync(words);
                return;
            }

            var name = _scene.Value.Blueprint.Guards[callee].Name;
            _heard.Value = null;
            _heard.Value = $"{name}: {await CallAsync(callee, words)}";
        }
        finally
        {
            _isCalling.Value = false;
        }
    }

    // ---------- the end ----------

    private void Ending(UIView view, Scene scene, Replay replay, bool isShared, Person me)
    {
        var best = replay.Lines.FirstOrDefault(l => l.IsBest);

        view.Column([Paper, "absolute inset-x-3 bottom-3 z-10 mx-auto max-w-lg gap-3 p-5 md:inset-x-auto md:bottom-8 md:left-8 md:w-[26rem] md:p-6", ComeIn], key: $"end-{replay.Id}", content: view =>
        {
            view.Column(["gap-0.5"], key: "what", content: view =>
            {
                view.Heading(["text-2xl leading-tight font-semibold text-balance md:text-3xl"], text: EndingOf(replay, isShared), level: 1);
                view.Text(["block text-base text-muted-foreground"], $"{replay.Blueprint.Name}, {(int)replay.Seconds / 60}:{(int)replay.Seconds % 60:00}");
            });

            if (best != null)
            {
                view.Text(["block text-xl leading-snug font-medium text-pretty"], key: "best", text: $"“{best.Words}”");
            }

            view.Row(["flex-wrap gap-2"], key: "next", content: view =>
            {
                if (isShared)
                {
                    view.Button([Button.PrimaryLg, "flex-1 rounded-full"], "Your turn", key: "turn", onClick: async () => Begin(replay.Blueprint));

                    if (_isOwn.Value)
                    {
                        view.OnlyHumansAct(view => view.Button([Button.OutlineErrorLg, "rounded-full"], "Delete this replay", key: "delete", onClick: DeleteWatchedAsync));
                    }

                    return;
                }

                // A building that was drawn during the job comes next
                var next = scene.Ready ?? (replay.IsDone ? Buildings.All.FirstOrDefault(b => b.Id != replay.Blueprint.Id) ?? Buildings.All[0] : replay.Blueprint);
                view.Button([Button.PrimaryLg, "flex-1 rounded-full"], next.Id == replay.Blueprint.Id ? "Try again" : next.Name, key: "again", onClick: async () => Begin(next));
                view.Button([Button.SecondaryLg, "rounded-full"], "Share", key: "share", icon: "share-2", onClick: () => ShareAsync(replay));

                if (me.Role != Role.Sneaker)
                {
                    view.Button([Button.SecondaryLg, "w-full rounded-full"], "I'll sneak next", key: "swap", onClick: async () => BecomeSneaker());
                }
            });
        });
    }

    private static string EndingOf(Replay replay, bool isShared)
    {
        var who = isShared ? replay.Name : "You";
        return !replay.IsDone ? $"{who} got to know the door well"
            : replay.Blueprint.Errand == Errand.Return ? $"{who} put {replay.Blueprint.ThingName} back"
            : $"{who} came home with {(isShared && replay.Blueprint.ThingName.StartsWith("your ", StringComparison.Ordinal) ? "their " + replay.Blueprint.ThingName[5..] : replay.Blueprint.ThingName)}";
    }

    // ---------- dialogs ----------

    private void Dialogs(UIView view)
    {
        Dialog(view, Menu.Friends, "Bring a crew", "Friends see the plan, hear the radio and work the lights from their phones.", Friends);
        Dialog(view, Menu.Buildings, "Where tonight?", "A new job begins when you choose a building.", Places);
        Dialog(view, Menu.Phone, "Ring a guard", "Say who you are and where the guard should go. The night waits.", Phone);
        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], title: "Share this night", description: "Whoever opens the link sees your replay and can try the same job.", open: _link.Value != null, onOpenChange: async open => _link.Value = open ? _link.Value : null, content: view =>
        {
            if (_link.Value is { } link)
            {
                view.Column(["gap-3"], content: view =>
                {
                    view.CopyField(app.JoinUrl(new { replay = link }), label: "Link");
                    view.Text(["block text-sm text-muted-foreground"], "It shows the guards and you, and nobody else from your crew. A replay that nobody opens for 90 days is deleted.");
                    view.OnlyHumansAct(view => view.Button([Button.OutlineErrorSm, "w-fit rounded-full"], "Stop sharing", onClick: StopSharingAsync));
                });
            }
        });

        // An agent may play along, but deleting somebody's data is that person's own decision
        view.OnlyHumansAct(view =>
            view.AlertDialog(open: _isForgetting.Value, onOpenChange: async open => _isForgetting.Value = open, title: "Delete your data?", description: "Your name, what the guards remember of you, the buildings you had drawn and the replays you shared are deleted, and links to those replays stop working. This can't be undone.",
                cancelLabel: "Keep it", actionLabel: "Delete", actionStyle: [Button.ErrorMd], onAction: ForgetMeAsync));
    }

    private void Dialog(UIView view, Menu menu, string title, string description, Action<UIView> content) =>
        view.Dialog(contentStyle: ["default", "max-w-md rounded-3xl"], key: $"menu-{menu}", title: title, description: description, open: _menu.Value == menu, onOpenChange: async open =>
        {
            _menu.Value = open ? menu : Menu.None;
            _problem.Value = null;
        }, content: view =>
        {
            if (_menu.Value == menu)
            {
                // The dialog covers the place where the page shows what went wrong
                if (_problem.Value is { } problem)
                {
                    view.Alert(problem, tone: SemanticTone.Error, key: "problem", onDismiss: async () => _problem.Value = null);
                }

                content(view);
            }
        });

    private void Friends(UIView view)
    {
        var link = app.JoinUrl(new { room = Room });

        view.Column(["gap-4"], content: view =>
        {
            view.Box(["self-center rounded-2xl bg-white p-3"], content: view => view.QR(["size-40"], value: link, size: 160, alt: "Friends join with this code"));
            view.CopyField(link, clamp: true, label: "Friends join with this link");
            view.Row(["items-end gap-2"], content: view =>
            {
                view.TextField(["default", "min-w-0 flex-1"], label: "Your name", bind: _nameDraft, maxLength: Words.LongestName, onSubmit: _ => RenameAsync());
                view.Button([Button.SecondaryMd], "Save", onClick: RenameAsync);
            });
            view.Column(["gap-1"], key: "people", content: view =>
            {
                foreach (var person in _people.Value)
                {
                    view.Row(["justify-between gap-3 text-base"], key: $"{person.Id}", content: view =>
                    {
                        view.Text(["font-medium"], person.Name);
                        view.Text(["text-muted-foreground"], JobOf(person.Role));
                    });
                }
            });

            if (Find(ReactiveScope.ClientId)?.Role != Role.Sneaker)
            {
                view.Button([Button.SecondaryMd], "Sneak yourself", key: "sneak", disabled: WhyNotBecomeSneaker() != null, disabledReason: WhyNotBecomeSneaker(), onClick: async () => BecomeSneaker());
            }

            view.Column(["gap-2 border-t border-border pt-3"], key: "data", content: view =>
            {
                view.Text(["block text-sm text-muted-foreground"], "What you say and write goes to AI services that check and answer it. Your name, talks and buildings are kept until 90 days after your last visit.");
                view.Button([Button.OutlineErrorSm, "w-fit rounded-full"], "Delete my data", onClick: async () =>
                {
                    _menu.Value = Menu.None;
                    _isForgetting.Value = true;
                });
            });
        });
    }

    private static string JobOf(Role role) => role switch
    {
        Role.Sneaker => "sneaks",
        Role.Map => "plan",
        Role.Radio => "radio",
        Role.Hands => "switches",
        Role.Radio | Role.Hands => "radio, switches",
        _ => "plan, radio, switches",
    };

    private void Places(UIView view) =>
        view.Column(["gap-4"], content: view =>
        {
            view.Column(["gap-1"], key: "ready", content: view =>
            {
                foreach (var blueprint in Buildings.All.Concat(_scene.Value.Ready is { } ready ? [ready] : []).Concat(_made.Value).DistinctBy(b => b.Id))
                {
                    view.Button([Button.GhostMd, "h-auto w-full justify-start rounded-2xl px-3 py-2.5 text-left"], key: blueprint.Id, onClick: async () =>
                    {
                        _menu.Value = Menu.None;
                        Begin(blueprint);
                    }, content: view => view.Column(["min-w-0 gap-0 items-start"], content: view =>
                    {
                        view.Text(["text-base font-semibold"], blueprint.Name);
                        view.Text(["text-sm whitespace-normal text-muted-foreground"], blueprint.Task);
                    }));
                }
            });

            view.Heading(["text-base font-semibold"], text: "Or name any building", level: 2);

            if (_scene.Value.Drawing is { } wish)
            {
                view.Row(["items-center gap-2 text-base"], key: "drawing", content: view =>
                {
                    view.Spinner(["size-4"]);
                    view.Text([], wish.Length > 0 ? $"The architect draws: {wish}" : "The architect is listening");
                });
            }
            else
            {
                view.Row(["flex-wrap gap-2"], key: "wishes", content: view =>
                {
                    foreach (var idea in Wishes)
                    {
                        view.Button([Button.SecondarySm, "rounded-full"], idea, key: idea, disabled: WhyNotDesign() != null, disabledReason: WhyNotDesign(), onClick: () => DesignAsync(idea));
                    }
                });
                view.Composer(["default", "rounded-full bg-white shadow-none"], key: "wish", placeholder: "A bakery on a ship", ariaLabel: "What kind of building", maxRows: 2, onSubmit: DesignAsync, onTalk: DesignAsync);
            }
        });

    private void Phone(UIView view)
    {
        var scene = _scene.Value;

        view.Column(["gap-3"], content: view =>
        {
            var callee = Crew.Callee(_callee.Value, scene.Blueprint.Guards.Count);

            if (callee < 0)
            {
                view.Text(["block text-base"], key: "who", text: "Who do you want to ring?");
            }

            CalleePicker(view, scene, withSneaker: false);

            if (callee >= 0)
            {
                if (_heard.Value is { } heard)
                {
                    view.Text(["block rounded-2xl bg-muted px-4 py-2.5 text-lg leading-snug", ComeIn], key: "heard", text: heard);
                }

                CallBar(view, scene);
            }
        });
    }
}
