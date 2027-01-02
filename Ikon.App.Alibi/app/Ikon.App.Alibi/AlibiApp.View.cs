/// <summary>The page: the room with the suspects, and under or beside it the board.</summary>
public partial class AlibiApp
{
    private const string Paper = "bg-card shadow-[0_2px_0_rgb(45_23_54/0.28)]";
    private const string Heading = "font-bold leading-[1.05] tracking-tight text-balance";
    private const string Appear = "motion-[0:opacity-0_translate-y-[6px],100:opacity-100_translate-y-0] motion-duration-250ms motion-ease-out";

    private bool IsBigScreen => _bigScreens.Contains(ReactiveScope.ClientId);

    private string InviteLink => app.JoinUrl(new { room = app.SessionIdentity.Room });

    private void Render(UIView view)
    {
        view.Column(["relative h-dvh w-full overflow-hidden bg-background bg-[url(/paper.png)] bg-blend-multiply text-foreground"], content: view =>
        {
            if (_play.Value is not { } play)
            {
                view.Row(["m-auto"], content: view => view.Text([Heading, "text-2xl"], "Opening the case"));
                return;
            }

            var screen = Screen.Of(play);
            Header(view, screen);

            view.Box(["mx-auto grid min-h-0 w-full max-w-[100rem] flex-1 grid-rows-[auto_minmax(0,1fr)] gap-3 px-3 pb-3 lg:grid-cols-[minmax(0,1.45fr)_minmax(25rem,1fr)] lg:grid-rows-1 lg:gap-6 lg:px-6 lg:pb-5"], key: screen.CaseId, content: view =>
            {
                view.Column(["min-h-0 min-w-0 gap-3"], content: view =>
                {
                    Stage(view, screen);
                    view.Box(["hidden lg:block"], content: view => TalkBar(view, screen, "wide"));
                });
                view.Column(["min-h-0 min-w-0 gap-3"], content: view =>
                {
                    view.Column(["min-h-0 flex-1 gap-3 overflow-y-auto"], content: view =>
                    {
                        if (screen.Culprit is { } culprit)
                        {
                            Verdict(view, screen, culprit);
                        }

                        Board(view, screen);
                    });
                    Choices(view, screen);
                    view.Box(["shrink-0 lg:hidden"], content: view => TalkBar(view, screen, "narrow"));
                });
            });

            if (_moment.Value is { } moment)
            {
                ClashView(view, screen, moment);
            }

            NamingDialog(view, screen);
            InviteDialog(view);
            MoreDialog(view, screen);
        });
    }

    private void Header(UIView view, Screen screen) =>
        view.Box(["mx-auto w-full max-w-[100rem] shrink-0 px-3 pb-2 pt-1 lg:px-6 lg:py-3"], key: "header", content: view =>
        {
            view.Row(["items-center gap-1"], content: view =>
            {
                view.Heading([Heading, "mr-auto min-w-0 truncate text-xl lg:text-3xl"], text: screen.Title, level: 1);

                foreach (var detective in _detectives.Value.Count > 1 ? _detectives.Value.Take(6) : [])
                {
                    view.Box(["hidden size-8 shrink-0 items-center justify-center rounded-full text-sm font-bold text-card sm:flex", $"bg-[{ColorOf(detective.Color)}]"], key: detective.Name,
                        props: new Dictionary<string, object> { ["title"] = detective.Name, ["role"] = "img", ["aria-label"] = detective.Name }, content: view => view.Text([], detective.Name[..1]));
                }

                view.Button([Button.GhostMd, "size-10 shrink-0 p-0"], icon: _hasSound.Value ? "volume-2" : "volume-x", ariaLabel: _hasSound.Value ? "Turn the sound off" : "Turn the sound on", onClick: async () => ToggleSound());
                view.Button([Button.GhostMd, "size-10 shrink-0 p-0"], icon: "user-plus", ariaLabel: "Invite", tooltip: "Invite", onClick: async () => _isInviting.Value = true);
                view.Button([Button.GhostMd, "size-10 shrink-0 p-0"], icon: "ellipsis", ariaLabel: "More", tooltip: "More", onClick: async () => _isMore.Value = true);
            });
            view.Text(["block text-sm leading-snug lg:text-lg"], screen.Happened);
        });

    private static string ColorOf(Cloth cloth) => cloth switch
    {
        Cloth.Poppy => "#B9341F",
        Cloth.Teal => "#1C6A6C",
        Cloth.Butter => "#946611",
        Cloth.Pink => "#B24D63",
        Cloth.Leaf => "#4C7028",
        Cloth.Sky => "#33708F",
        _ => "#5F2B56",
    };

    private void Stage(UIView view, Screen screen) =>
        view.Box(["relative h-[33dvh] w-full overflow-hidden rounded-xl bg-[#1C6A6C] shadow-[0_3px_0_rgb(45_23_54/0.3)] lg:h-auto lg:min-h-0 lg:flex-1"], key: "stage", content: view =>
        {
            if (_picture.Value.Length > 0)
            {
                view.Image(["absolute inset-0 size-full object-cover"], src: _picture.Value, alt: "");
            }

            view.Row(["absolute inset-x-0 bottom-[17%] top-[20%] items-end justify-center px-1 lg:px-6"], key: "suspects", content: view =>
            {
                for (var i = 0; i < screen.Suspects.Count; i++)
                {
                    SuspectButton(view, screen, i);
                }
            });
            Things(view, screen);
            Speech(view, screen);
        });

    private void SuspectButton(UIView view, Screen screen, int who)
    {
        var (suspect, talk) = (screen.Suspects[who], _talks.Value[who]);
        var isChosen = _chosen.Value == who && !IsBigScreen;
        var speaker = _talks.Value.ToList().FindIndex(t => t.IsSpeaking);

        // Whoever talks is looked at by the others
        var gaze = speaker < 0 || speaker == who ? 0 : Math.Sign(speaker - who);

        view.Column(["relative h-full min-w-0 max-w-[17rem] flex-1 items-center"], key: $"suspect-{who}", content: view =>
        {
            view.PushToTalkButton(["group relative min-h-0 w-full flex-1 cursor-pointer touch-none select-none bg-transparent p-0 outline-none transition-transform disabled:pointer-events-none duration-200 focus-visible:brightness-110 data-[ikon-capture-state=live]:scale-105 data-[ikon-capture-state=pressed]:scale-105",
                    isChosen ? "scale-100" : "scale-95 hover:scale-100"],
                key: "press", holdReleaseDelayMs: 250, disabled: screen.Culprit != null || IsBigScreen, ariaLabel: $"Hold to talk to {suspect.Name}, {suspect.Role}",
                onCaptureStart: async _ => HoldDown(who), onPermissionChanged: async _ => Choose(who),
                content: view => view.Suspect(["absolute inset-0 size-full"], suspect.Look, talk.Mood, SlotOf(who), talk.Torn, gaze));
            view.Button(["relative -mt-7 mb-1 max-w-full shrink-0 truncate rounded-md px-2 py-0.5 text-sm font-bold lg:px-3 lg:text-lg", isChosen ? "bg-[#14595B] text-card" : "bg-card text-foreground", suspect.IsCleared ? "opacity-70" : ""],
                key: "name", text: suspect.Name, ariaLabel: $"{suspect.Name}, {suspect.Role}", tooltip: suspect.Role, onClick: async () => Choose(who));

            if (talk.IsBusy && _detectives.Value.Count > 1)
            {
                view.Text([$"absolute top-0 rounded-md px-2 text-xs font-bold {Paper}"], key: "with", text: $"With {talk.By}");
            }
        });
    }

    /// <summary>The table in front of the suspects, with what was found.</summary>
    private void Things(UIView view, Screen screen) =>
        view.Row(["absolute inset-x-0 bottom-0 h-[17%] items-center justify-center gap-1 bg-[#5F2B56] shadow-[0_-3px_0_rgb(45_23_54/0.3)] lg:gap-5"], key: "table", content: view =>
        {
            for (var i = 0; i < screen.Things.Count; i++)
            {
                var (index, thing) = (i, screen.Things[i]);
                view.Button(["h-full max-w-24 flex-1 cursor-pointer bg-transparent p-1 transition-transform hover:-translate-y-1", _held.Value == i ? "-translate-y-1 scale-110" : ""],
                    key: $"thing-{i}", ariaLabel: $"Look at {thing.Name}", tooltip: thing.Name, onClick: async () => PickUp(index), content: view =>
                        view.Thing(["mx-auto size-11 lg:size-20", thing.Text.Length > 0 ? "" : "motion-[0:rotate-0,8:rotate-[-7deg],16:rotate-6,24:rotate-0,100:rotate-0] motion-duration-3500ms motion-loop motion-reduce:motion-none"], thing.Kind));
            }
        });

    /// <summary>What the chosen suspect last said, or the thing in the person's hand.</summary>
    private void Speech(UIView view, Screen screen)
    {
        const string bubble = $"absolute inset-x-1.5 top-1.5 mx-auto max-w-2xl items-start gap-3 rounded-lg px-2.5 py-1.5 lg:top-4 lg:px-5 lg:py-3 {Paper} {Appear}";

        if (_held.Value is { } held && screen.Things[held] is { Text.Length: > 0 } thing)
        {
            view.Row([bubble], key: $"held-{held}", content: view =>
            {
                view.Thing(["size-11 shrink-0 lg:size-16"], thing.Kind);
                view.Column(["min-w-0 flex-1"], content: view =>
                {
                    view.Text(["font-bold"], thing.Name);
                    view.Text(["text-sm leading-snug lg:text-lg"], thing.Text);
                });
                view.Button([Button.GhostSm, "shrink-0 p-1"], icon: "x", ariaLabel: "Put it back", onClick: async () => _held.Value = null);
            });
            return;
        }

        var who = IsBigScreen ? Math.Max(0, _talks.Value.ToList().FindIndex(t => t.IsBusy)) : Math.Min(_chosen.Value, screen.Suspects.Count - 1);
        var talk = _talks.Value[who];

        // Until the check has passed, a question is shown to nobody but the one who asked it
        var question = !talk.IsThinking ? talk.Question : talk.By == NameOf(ReactiveScope.UserId) ? _asked.Value : "";

        if (!talk.IsThinking && question.Length == 0 && talk.Words.Length == 0)
        {
            return;
        }

        view.Column([bubble, "gap-0.5"], key: $"words-{who}", content: view =>
        {
            if (question.Length > 0)
            {
                view.Text(["line-clamp-1 text-sm text-muted-foreground", talk.IsThinking ? "" : "max-lg:hidden"], question);
            }

            view.Text(["text-sm font-medium leading-snug lg:text-xl"], talk.IsThinking ? $"{screen.Suspects[who].Name} is thinking" : talk.Words);
        });
    }

    private void TalkBar(UIView view, Screen screen, string key)
    {
        if (IsBigScreen)
        {
            view.Row([$"items-center gap-4 rounded-lg p-3 {Paper}"], key: key, content: view =>
            {
                view.QR(["size-28"], value: InviteLink, size: 160, alt: "Join with a phone");
                view.Text([Heading, "text-2xl"], "Join with your phone and ask");
            });
            return;
        }

        view.Column(["gap-2"], key: key, content: view =>
        {
            if (_problem.Value is { } problem)
            {
                view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
            }

            if (screen.Culprit != null)
            {
                return;
            }

            var who = Math.Min(_chosen.Value, screen.Suspects.Count - 1);
            view.Composer(["default", $"rounded-lg text-lg {Paper}"], value: _draft.Value, placeholder: $"Ask {screen.Suspects[who].Name}", ariaLabel: $"Ask {screen.Suspects[who].Name}", maxRows: 3, sendLabel: "Ask",
                onValueChange: async text => _draft.Value = text,
                onSubmit: async text => Ask(who, text),
                onTalk: async said =>
                {
                    // A press on the bar has no failure handler of its own
                    try
                    {
                        Ask(who, said);
                    }
                    catch (UserException refused)
                    {
                        _problem.Value = refused.Message;
                    }
                });
        });
    }
}
