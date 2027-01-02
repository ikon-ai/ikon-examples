public partial class DryRunApp
{
    private const string Label = "font-mono text-[11px] font-medium uppercase tracking-[0.14em] text-muted-foreground";
    private const string TextButton = "h-auto rounded-none px-0 py-1 text-sm font-medium text-muted-foreground hover:bg-transparent hover:text-foreground";
    private const string Pill = "h-12 rounded-full px-6 text-base font-semibold";
    private const string You = "#E8502A";
    private const string Them = "#0F5F6B";

    // What a person said and what was said to them stays out of feedback pictures and away from agents that read the page
    private static readonly IReadOnlyDictionary<string, object> Private = new Dictionary<string, object> { [UIViewNode.PrivateProp] = "1" };

    // The address of the person's own room, shown as a link when the page could not go there by itself
    private readonly ClientReactive<string?> _home = new(null);

    private static readonly ClientAudioCaptureOptions Microphone = new() { AutoGainControl = true, EchoCancellation = true, NoiseSuppression = true };

    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isList = new(false);

    // The scene whose card is open, and what the person wrote on it
    private readonly ClientReactive<string?> _pick = new(null);
    private readonly ClientReactive<string> _who = new("");
    private readonly ClientReactive<string> _want = new("");

    // What is being typed in place of saying it. It is kept when it is refused, so that nobody types it twice
    private readonly ClientReactive<string> _say = new("");

    private void Render(UIView view)
    {
        if (app.Clients[ReactiveScope.ClientId] is not { } client)
        {
            return;
        }

        var room = _room.Value;
        var page = _page.Value;
        var isLink = client.Parameters.Debrief is { Length: > 0 };

        view.Box(["relative flex h-dvh w-full flex-col overflow-hidden bg-background text-foreground"], content: view =>
        {
            if (page != null || isLink)
            {
                Header(view, room, isLink, isWide: true);
                Problem(view);
                PageBody(view, page, isLink);
            }
            else if (room.Stage is Stage.Wrapping or Stage.Debrief && room.Debrief is { } debrief)
            {
                Header(view, room, isLink, isWide: true);
                Problem(view);
                Scroll(view, view => DebriefBody(view, debrief, room.Notice, isLink, onClose: LeaveAsync), isWide: true);
            }
            else
            {
                var scene = Scenes.Of(room.Scene) ?? Sample.Scene;

                view.Box(["flex min-h-0 flex-1 flex-col lg:flex-row"], content: view =>
                {
                    view.Box(["relative h-[50dvh] w-full shrink-0 lg:h-full lg:flex-1"], key: "table", content: view => view.DryRunTable(room, scene, !_isMuted.Value, room.Stage == Stage.Sample ? Sample.Goal : _intro.Split('\n')[^1]));

                    view.Column(["min-h-0 w-full flex-1 gap-0 border-t border-border bg-card lg:w-[440px] lg:flex-none lg:border-l lg:border-t-0"], key: "panel", content: view =>
                    {
                        Header(view, room, isLink, isWide: false);
                        Problem(view);

                        if (room.Stage == Stage.Live)
                        {
                            Live(view, room, scene);
                        }
                        else
                        {
                            Lobby(view, room);
                        }
                    });
                });
            }

            SetupDialog(view);
            ListDialog(view);
            AboutDialog(view);
        });
    }

    private void Problem(UIView view)
    {
        if (_problem.Value is { } problem)
        {
            view.Box(["shrink-0 px-5 pb-2 lg:px-7"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Warning, onDismiss: async () => _problem.Value = null));
        }

        if (_home.Value is { } home)
        {
            view.Box(["shrink-0 px-5 pb-2 lg:px-7"], key: "home-link", content: view => view.Link(["text-base font-medium underline"], href: home, text: "Open your own rehearsals"));
        }
    }

    /// <summary>Tells a visitor who has not signed in what their rehearsals are tied to, and offers to sign in.</summary>
    private void Guest(UIView view)
    {
        if (!_isGuest.Value)
        {
            return;
        }

        view.Column(["gap-1 rounded-xl bg-muted px-4 py-3"], key: "guest", content: view =>
        {
            view.Text(["text-sm leading-snug text-muted-foreground"], "You are not signed in, so your rehearsals belong to this browser. In another browser, or after this one's data is cleared, you can't open them, delete them or stop a link you shared.");
            view.Button([Button.GhostSm, TextButton, "self-start"], "Sign in to keep them with your account", key: "sign-in",
                onClick: async () => await ClientFunctions.LoginShowAsync("Sign in to keep your rehearsals with your account. Rehearsals you did as a guest stay with this browser."));
        });
    }

    private void Header(UIView view, RoomView room, bool isLink, bool isWide) =>
        view.Row(["shrink-0 items-center justify-between gap-3 px-5 pb-2 pt-3 lg:px-7 lg:pt-5", isWide ? "mx-auto w-full max-w-6xl" : ""], key: "header", content: view =>
        {
            view.Row(["items-center gap-2"], content: view =>
            {
                view.Box(["h-2.5 w-2.5 rounded-full bg-brand-solid"]);
                view.Text(["font-mono text-sm font-semibold uppercase tracking-[0.22em]"], "Dry Run");
            });
            view.Row([Layout.Row.Actions, "items-center gap-4"], content: view =>
            {
                if (!isLink && _list.Value.Count > 0 && room.Stage != Stage.Live)
                {
                    view.Button([Button.GhostSm, TextButton], "Rehearsals", key: "list", onClick: async () => _isList.Value = true);
                }

                // The voices play at the table only, so a debrief has no switch for them
                if (!isLink && !isWide && room.Stage is Stage.Sample or Stage.Live)
                {
                    view.Button([Button.GhostSm, TextButton], _isMuted.Value ? "Sound off" : "Sound on", key: "sound", ariaLabel: _isMuted.Value ? "Turn the voices on" : "Turn the voices off", onClick: () => MuteAsync(!_isMuted.Value));
                }

                view.Button([Button.GhostSm, TextButton], "About", key: "about", onClick: async () => _isAbout.Value = true);
            });
        });

    private static void Scroll(UIView view, Action<UIView> content, bool isWide = false) =>
        view.Box(["min-h-0 flex-1"], content: view => view.ScrollArea(rootStyle: ["h-full w-full"], content: view =>
            view.Column([isWide ? "mx-auto w-full max-w-6xl gap-8 px-5 pb-10 pt-2 lg:px-7" : "gap-5 px-5 pb-6 pt-2 lg:px-7"], content: content)));

    /// <summary>The first screen: the sample plays on the table, and the scenes wait to be picked.</summary>
    private void Lobby(UIView view, RoomView room) =>
        Scroll(view, view =>
        {
            view.Column(["gap-2 pt-1 lg:pt-4"], content: view =>
            {
                view.Text(["font-heading text-[28px] font-semibold leading-[1.08] tracking-tight lg:text-[40px]"], "Rehearse the hard conversation");
                view.Text(["text-base leading-snug text-muted-foreground"], "Say it aloud to an AI that pushes back. Then see where the conversation turned.");
            });

            if (room.Notice is { } notice)
            {
                view.Box(["border-l-2 border-brand py-1 pl-4"], key: "notice", content: view => view.Text(["text-base leading-snug"], notice));
            }

            if (_isSilent.Value)
            {
                view.Text(["text-sm leading-snug text-muted-foreground"], key: "silent", text: "Sound isn't available right now, so the sample and the other side's ready lines are shown as text.");
            }

            view.Column(["gap-0"], key: "scenes", content: view =>
            {
                view.Text([Label, "pb-2"], "Pick a scene");

                foreach (var scene in Scenes.All)
                {
                    view.Button([Button.GhostMd, "h-auto w-full justify-between gap-3 whitespace-normal rounded-none border-t border-border px-0 py-3 text-left hover:bg-transparent"], key: scene.Key, ariaLabel: scene.Title,
                        onClick: async () => Pick(scene), content: view =>
                        {
                            view.Column(["min-w-0 gap-0.5"], content: view =>
                            {
                                view.Text(["text-lg font-semibold leading-tight"], scene.Title);
                                view.Text(["text-sm font-normal leading-snug text-muted-foreground"], scene.Pitch);
                            });
                            view.Text(["shrink-0 font-mono text-lg text-brand-secondary"], "→");
                        });
                }
            });

            view.Column(["gap-3 border-t border-border pt-4"], key: "sample", content: view =>
            {
                view.Text([Label], "On the table now: a recorded sample");
                view.Row(["flex-wrap items-center gap-3"], content: view =>
                {
                    view.Button([Button.OutlineMd, "h-11 rounded-full px-5 text-sm font-semibold"], room.IsHeard ? "Playing with sound" : "Hear the sample", key: "hear", disabled: room.IsHeard, onClick: HearSampleAsync);
                    view.Button([Button.GhostSm, TextButton], "See its debrief", key: "sample-debrief", onClick: OpenSampleAsync);
                });
            });

            view.Text(["text-xs leading-relaxed text-muted-foreground"], "The other side is an AI with a voice. It gives no legal, medical or financial advice. A rehearsal is six minutes at most on its own clock, and your voice is never kept.");
        });

    private void Pick(Scene scene)
    {
        _who.Value = scene.You;
        _want.Value = scene.Goal;
        _pick.Value = scene.Key;
    }

    private void SetupDialog(UIView view)
    {
        var scene = Scenes.Of(_pick.Value);

        view.Dialog(contentStyle: ["default", "max-h-[92dvh] max-w-lg overflow-y-auto rounded-[20px]"], title: scene?.Title ?? "", description: scene?.Pitch ?? "", open: scene != null, onOpenChange: async open => _pick.Value = open ? _pick.Value : null, content: view =>
        {
            if (scene == null)
            {
                return;
            }

            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-1 rounded-xl bg-muted px-4 py-3"], content: view =>
                {
                    view.Text([Label], "Across the table");
                    view.Text(["text-base font-semibold"], scene.Name);
                    view.Text(["text-sm text-muted-foreground"], $"{scene.Role}, {scene.Company}. You argue about the {scene.Term}.");
                });
                view.TextField(["default", "w-full"], key: "who", label: "Who you are", bind: _who, maxLength: 180, multiline: true, rows: 2, props: Private);
                view.TextField(["default", "w-full"], key: "want", label: "What you want", bind: _want, maxLength: 200, multiline: true, rows: 2, props: Private);
                Guest(view);

                if (_problem.Value is { } problem)
                {
                    view.Alert(problem, tone: SemanticTone.Warning, onDismiss: async () => _problem.Value = null);
                }

                view.Button([Button.PrimaryMd, Pill, "w-full"], "Start", key: "start", onClick: async () =>
                {
                    await StartAsync(scene.Key, _who.Value.Trim(), _want.Value.Trim());
                    _pick.Value = null;
                    _problem.Value = null;
                });
                view.Text(["text-xs leading-relaxed text-muted-foreground"], $"{scene.Name.Split(' ')[0]} speaks first. Turn on the mic and answer, or type. You can talk over each other. Six minutes at most on the rehearsal's clock.");
            });
        });
    }

    /// <summary>A rehearsal that is going on: what was said, newest first, and the bar with the microphone.</summary>
    private void Live(UIView view, RoomView room, Scene scene)
    {
        var first = scene.Name.Split(' ')[0];

        view.Column(["shrink-0 gap-0.5 px-5 pb-2 lg:px-7"], key: "who", content: view =>
        {
            view.Text(["text-lg font-semibold leading-tight"], scene.Title);
            view.Text(["text-sm text-muted-foreground"], $"{scene.Name}, {scene.Role.ToLowerInvariant()} at {scene.Company}");
        });

        if (room.Notice is { } notice)
        {
            view.Box(["mx-5 mb-2 border-l-2 border-brand py-0.5 pl-3 lg:mx-7"], key: "notice", content: view => view.Text(["text-sm leading-snug"], notice));
        }

        Scroll(view, view =>
        {
            if (room.Lines.Count(l => l.IsYou) == 0)
            {
                view.Text(["text-sm leading-snug text-muted-foreground"], key: "hint", text: $"Turn on the mic and answer {first}. The mic stays open, so just talk. You can cut in.");
            }

            view.Column(["gap-0"], key: "lines", props: Private, content: view =>
            {
                foreach (var line in room.Lines.Reverse())
                {
                    LineRow(view, line, first, onRetry: line.CanRetry ? () => RetryAsync(room.Number, line.Index, line.StartMs) : null, isLive: true);
                }
            });
        });

        view.Column(["shrink-0 gap-2 border-t border-border px-5 pb-4 pt-3 lg:px-7 lg:pb-6"], key: "bar", content: view =>
        {
            view.Row(["items-center gap-2"], content: view =>
            {
                // The button stays through the whole rehearsal: taking it away would close the microphone
                view.MicToggleButton(["default", MicButton.States, "h-12 shrink-0 rounded-full bg-brand-solid px-5 text-sm font-semibold text-primary-foreground hover:bg-brand-solid"],
                    key: "mic", text: "Mic", permissionText: "Turn on the mic", permissionDeniedText: "Mic is blocked", audioOptions: Microphone);
                view.Box(["min-w-0 flex-1"], content: view =>
                    view.TextField(["default", "h-12 w-full rounded-full border-border bg-muted px-5 text-base"], key: "say", placeholder: "Or type it", ariaLabel: "Type what you say", maxLength: LongestTyped, bind: _say, clearOnSubmit: false, onSubmit: TypeAsync, props: Private));
                view.Button([Button.OutlineMd, "h-12 shrink-0 rounded-full px-5 text-sm font-semibold"], "End", key: "end", ariaLabel: "End the rehearsal", onClick: StopAsync);
            });
        });
    }

    private static void LineRow(UIView view, LineView line, string first, Func<Task>? onRetry, bool isLive, int pin = 0, string me = "You") =>
        view.Column(["gap-0.5 border-t border-border py-2.5"], key: $"line-{line.Index}", content: view =>
        {
            view.Row(["min-h-5 items-center justify-between gap-3"], content: view =>
            {
                view.Row(["min-w-0 flex-wrap items-center gap-x-2 gap-y-0.5"], content: view =>
                {
                    view.Text([Label, $"text-[{(line.IsYou ? You : Them)}]"], line.IsYou ? me : first);

                    if (pin > 0)
                    {
                        view.Text(["flex h-4 w-4 items-center justify-center rounded-full bg-foreground font-mono text-[10px] font-semibold text-background"], pin.ToString(CultureInfo.InvariantCulture));
                    }

                    if (line.Note.Length > 0 && !isLive)
                    {
                        view.Text(["font-mono text-[11px] text-muted-foreground"], line.Note);
                    }
                    else if (isLive && !line.IsYou && line.Note.Length > 0)
                    {
                        view.Text(["font-mono text-[11px] text-muted-foreground"], line.Note);
                    }
                });

                if (onRetry != null)
                {
                    view.Button([Button.GhostSm, TextButton, "shrink-0 py-0 text-xs"], "Try again", key: "retry", ariaLabel: "Try again: start a new rehearsal from just before this line. This one is kept", onClick: onRetry);
                }
            });

            if (line.Text.Length > 0)
            {
                view.Text(["text-base leading-snug", line.IsCutShort ? "text-muted-foreground" : ""], line.Text);
            }

            // What was never said because the line was cut short
            if (line.Unheard.Length > 0)
            {
                view.Text(["text-base leading-snug text-muted-foreground line-through"], line.Unheard);
            }
        });

    private void PageBody(UIView view, Opened? page, bool isLink)
    {
        if (page is not { IsLoaded: true })
        {
            view.Box(["mx-auto w-full max-w-6xl flex-1 px-5 pt-6 lg:px-7"], content: view => view.Text(["text-base text-muted-foreground"], "Opening the debrief"));
            return;
        }

        if (page.View is not { } debrief)
        {
            Scroll(view, view =>
            {
                view.Text(["pt-4 font-heading text-2xl font-semibold"], page.IsFailed ? "The debrief can't be read right now" : "This debrief is private or gone");
                view.Text(["text-base text-muted-foreground"], page.IsFailed ? "Open the link again in a moment." : "The owner has not shared this debrief, or has deleted it, or nobody has opened it for 90 days.");
                view.Button([Button.PrimaryMd, Pill, "self-start"], isLink ? "Rehearse one yourself" : "Back", key: "home", onClick: () => LeavePageAsync(isLink));
            }, isWide: true);
            return;
        }

        Scroll(view, view => DebriefBody(view, debrief, null, isLink, onClose: () => LeavePageAsync(isLink)), isWide: true);
    }

    private async Task LeavePageAsync(bool isLink)
    {
        if (isLink)
        {
            await GoHomeAsync();
            return;
        }

        // Back to the first screen, not to a debrief that the room still holds from earlier
        _page.Value = null;
        await LeaveAsync();
    }

    /// <summary>A link's page becomes the person's own room, at the app's address without the link. A page that can't go there by itself shows the address as a link.</summary>
    private async Task GoHomeAsync()
    {
        var home = app.JoinUrl(new { });

        if (!await ClientFunctions.NavigateToAsync(home))
        {
            _home.Value = home;
        }
    }

    /// <summary>"Try again" in a debrief: a new rehearsal from that moment, in the person's own room. On a link's page, which shows only the debrief, the page goes to that room.</summary>
    private async Task BranchAsync(string id, LineView line, bool isLink)
    {
        if (await ResumeAsync(id, line.Index, line.StartMs) && isLink)
        {
            await GoHomeAsync();
        }
    }

    private void DebriefBody(UIView view, DebriefView debrief, string? notice, bool isLink, Func<Task> onClose)
    {
        var scene = Scenes.Of(debrief.Scene) ?? Sample.Scene;
        var facts = debrief.Facts;
        var first = scene.Name.Split(' ')[0];

        // Only the owner is "you" in a debrief: the sample has its seller, and a reader of a link sees "they"
        var me = debrief.IsSample ? Sample.You.Split(',')[0] : debrief.IsMine ? "You" : "They";

        // Only the owner can start from a moment of it, and only once it is saved: the new rehearsal is saved beside it, and it stays as it is
        Func<LineView, Task>? onRetry = debrief is { IsMine: true, IsSample: false, IsWriting: false, IsLost: false, Id: { } saved } ? line => BranchAsync(saved, line, isLink) : null;

        view.Column(["gap-3 pt-2 lg:pt-4"], key: "top", content: view =>
        {
            view.Text([Label], debrief.IsSample ? $"Debrief of the recorded sample · {scene.Title}" : debrief.IsMine ? $"Debrief · {scene.Title}" : $"A shared debrief · {scene.Title}");
            view.Text(["font-heading text-[34px] font-semibold leading-[1.05] tracking-tight lg:text-[56px]"], facts.Outcome switch
            {
                Outcome.Deal when facts.Terms is { } terms => $"Deal at {scene.Say(terms)}",
                Outcome.NoDeal => $"{first} walked away",
                _ => "No deal yet",
            });
            view.Text(["max-w-2xl text-lg leading-snug text-muted-foreground"], facts.Outcome switch
            {
                Outcome.Deal when facts.LeftOnTheTable is 0 => $"{first} opened at {scene.Say(facts.Opening)} and would have gone no further than {scene.Say(facts.Best)}. {me} reached that limit.",
                Outcome.Deal => $"{first} opened at {scene.Say(facts.Opening)} and would have gone to {scene.Say(facts.Best)}.",
                Outcome.NoDeal => $"{first} ran out of patience. The furthest {first} would have gone was {scene.Say(facts.Best)}.",
                _ => $"{first} stood at {scene.Say(facts.Course[^1].Position)} when it ended, and would have gone to {scene.Say(facts.Best)}.",
            });

            if (debrief.DealOffer >= 0 && debrief.DealOffer < debrief.Lines.Count && debrief.DealAccept >= 0 && debrief.DealAccept < debrief.Lines.Count)
            {
                // The two lines that made the deal: one put the number on the table, the other took it
                var (offered, took) = (debrief.Lines[debrief.DealOffer], debrief.Lines[debrief.DealAccept]);
                view.Text(["max-w-2xl text-sm leading-relaxed text-muted-foreground"], key: "deal", props: Private,
                    text: $"{(offered.IsYou ? me : first)} put the number on the table: “{offered.Text}” {(took.IsYou ? me : first)} took it: “{took.Text}”");
            }

            if (debrief.IsBranch)
            {
                view.Text(["text-sm text-muted-foreground"], key: "branch", text: debrief.IsMine ? "This rehearsal began at a moment of an earlier one. The earlier one is in your list as it was." : "This rehearsal began at a moment of an earlier one.");
            }

            if (notice != null)
            {
                view.Text(["text-sm text-muted-foreground"], notice);
            }
        });

        view.Box(["grid grid-cols-2 gap-x-6 gap-y-5 border-y border-border py-5 lg:grid-cols-4"], key: "facts", content: view =>
        {
            var who = me;
            Fact(view, "Talk share", $"{facts.TalkShare}%", $"{facts.YourWords} of {facts.YourWords + facts.TheirWords} words");
            Fact(view, "Longest speech", facts.LongestSeconds > 0 ? $"{(int)Math.Round(facts.LongestSeconds)} s" : $"{facts.LongestWords} words", facts.LongestSeconds > 0 ? $"{facts.LongestWords} words in the longest line" : "typed, so not timed");
            Fact(view, "Questions", $"{facts.Open + facts.Closed}", $"{facts.Open} open, {facts.Closed} closed");
            Fact(view, "Interruptions", $"{facts.YouCutIn} · {facts.TheyCutIn}", $"{(debrief.IsSample ? who : who.ToLowerInvariant())} cut in · {first} cut in");
            // A recognizer leaves out many an "um", so the count says how many were written down, not how many were said
            Fact(view, "Filler words", $"{facts.Fillers} or more", facts.YourWords > 0 ? string.Create(CultureInfo.InvariantCulture, $"{100.0 * facts.Fillers / facts.YourWords:0.#} per 100 words, as far as they were written down") : "");
            Fact(view, "Pace", facts.Pace > 0 ? $"{facts.Pace}" : "–", facts.Pace > 0 ? "words a minute" : "typed, so not timed");
            Fact(view, "First number", facts.FirstNumberSeconds is { } at ? Clock(at) : "never", facts.FirstNumberSeconds != null ? "into the conversation" : "no number was put on the table");
            Fact(view, "Hidden facts", $"{facts.Found} of {facts.Hidden}", "uncovered by asking");
        });

        view.Box(["grid grid-cols-1 gap-8 lg:grid-cols-[minmax(0,1.25fr)_minmax(0,1fr)] lg:gap-12"], key: "body", content: view =>
        {
            view.Column(["min-w-0 gap-8"], content: view =>
            {
                view.Column(["gap-2"], key: "timeline", content: view =>
                {
                    view.Text([Label], "How it went");
                    view.Box(["h-[230px] w-full"], content: view => view.DryRunTimeline(debrief, scene, me));
                });

                view.Column(["gap-2"], key: "hidden", content: view =>
                {
                    view.Text([Label], $"What {first} kept back");

                    foreach (var secret in scene.Secrets)
                    {
                        var isFound = debrief.Found.Contains(secret.Key);
                        view.Row(["items-baseline gap-3 border-t border-border py-2"], key: secret.Key, content: view =>
                        {
                            view.Text(["w-16 shrink-0 font-mono text-[11px] uppercase tracking-[0.14em]", isFound ? "text-foreground" : "text-muted-foreground"], isFound ? "Found" : "Missed");
                            view.Text(["text-base leading-snug", isFound ? "" : "text-muted-foreground"], secret.Title);
                        });
                    }
                });

                view.Column(["gap-0"], key: "comments", props: Private, content: view =>
                {
                    view.Text([Label, "pb-2"], debrief.IsSample ? "Three moments, written for this sample" : "Three moments at most, from an AI coach");

                    if (debrief.IsWriting)
                    {
                        view.Text(["border-t border-border py-3 text-base text-muted-foreground"], "Writing the comments");
                    }
                    else if (debrief.Comments.Count == 0)
                    {
                        view.Text(["border-t border-border py-3 text-base text-muted-foreground"], debrief.Noted > 0 ? "No comment passed the checks this time. The counted facts are above." : "No comments this time. The counted facts are above.");
                    }

                    for (var i = 0; i < debrief.Comments.Count; i++)
                    {
                        var comment = debrief.Comments[i];
                        var number = i + 1;
                        var turn = debrief.Lines.FirstOrDefault(l => l.CanRetry && l.Index >= comment.Line) ?? debrief.Lines.LastOrDefault(l => l.CanRetry);

                        view.Column(["gap-2 border-t border-border py-4"], key: $"comment-{i}", content: view =>
                        {
                            view.Row(["items-start gap-3"], content: view =>
                            {
                                view.Text(["mt-1 flex h-5 w-5 shrink-0 items-center justify-center rounded-full bg-foreground font-mono text-[11px] font-semibold text-background"], number.ToString(CultureInfo.InvariantCulture));
                                view.Column(["min-w-0 gap-1.5"], content: view =>
                                {
                                    var isYours = comment.Line >= 0 && comment.Line < debrief.Lines.Count && debrief.Lines[comment.Line].IsYou;
                                    view.Text(["border-l-2 pl-3 text-lg font-medium leading-snug", $"border-[{(isYours ? You : Them)}]"], $"“{comment.Quote}”");
                                    view.Text(["text-base leading-snug text-muted-foreground"], comment.Text);

                                    if (onRetry != null && turn is { } back)
                                    {
                                        view.Button([Button.GhostSm, TextButton, "self-start text-brand-secondary hover:text-brand-secondary"], "Try this moment again", key: "again",
                                            ariaLabel: "Try this moment again: start a new rehearsal from it. This one is kept", onClick: () => onRetry(back));
                                    }
                                });
                            });
                        });
                    }
                });
            });

            view.Column(["min-w-0 gap-0"], key: "transcript", props: Private, content: view =>
            {
                view.Text([Label, "pb-2"], "What was said");

                if (onRetry != null)
                {
                    view.Text(["pb-2 text-sm leading-snug text-muted-foreground"], "“Try again” starts a new rehearsal from just before a line. This one stays as it is, and both are in your list.");
                }

                foreach (var line in debrief.Lines)
                {
                    var pin = debrief.Comments.ToList().FindIndex(c => c.Line == line.Index) + 1;
                    LineRow(view, line, first, onRetry != null && line.CanRetry ? () => onRetry(line) : null, isLive: false, pin, me);
                }
            });
        });

        view.Column(["gap-4 border-t border-border pt-5"], key: "foot", content: view =>
        {
            if (debrief.Proposed > 0 || debrief.Noted > 0)
            {
                view.Text(["max-w-3xl text-sm leading-relaxed text-muted-foreground"], key: "measured", text:
                    $"Code kept {first} to the rules: it refused {debrief.Refused} of the {debrief.Proposed} moves and lines the AI proposed{(debrief.IsBranch ? " since this rehearsal began at the earlier one's moment" : "")}, and {debrief.NotesRefused} of its {debrief.Noted} comments."
                    + (debrief.ReplyMs > 0 ? string.Create(CultureInfo.InvariantCulture, $" {first} began to answer {debrief.ReplyMs / 1000.0:0.0} s after the last word said to them, on average.") : ""));
            }

            if (debrief.IsSample)
            {
                view.Text(["max-w-3xl text-sm leading-relaxed text-muted-foreground"], "The sample is a script written for this app, with invented people and recorded AI voices. The same code counts its facts and the facts of your rehearsals.");
            }

            if (debrief.IsLost)
            {
                view.Text(["text-sm text-muted-foreground"], "This debrief could not be saved, so it is only on this page, and no moment of it can be tried again.");
            }

            if (debrief is { IsMine: true, IsShared: true, Id: { } shared })
            {
                view.CopyField(app.JoinUrl(new { debrief = shared }), label: "Anybody with this link can read this debrief", style: ["default", "w-full max-w-xl"]);
            }

            view.Row(["flex-wrap items-center gap-x-5 gap-y-2"], content: view =>
            {
                view.Button([Button.PrimaryMd, Pill], debrief.IsMine ? "New rehearsal" : debrief.IsSample ? "Rehearse one yourself" : "Rehearse one yourself", key: "close", onClick: onClose);

                if (debrief is { IsMine: true, Id: { } id, IsWriting: false })
                {
                    view.Button([Button.GhostSm, TextButton], debrief.IsShared ? "Stop sharing" : "Share by link", key: "share", onClick: () => debrief.IsShared ? UnshareAsync(id) : ShareAsync(id));
                    view.AlertDialog(title: "Delete this rehearsal?", description: "The transcript and the debrief are deleted for good, and the link stops working.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                        onAction: () => DeleteOneAsync(id), trigger: view => view.Button([Button.OutlineErrorSm], "Delete", key: "delete"));
                }
            });
        });
    }

    private static string Clock(double seconds) => string.Create(CultureInfo.InvariantCulture, $"{(int)seconds / 60}:{(int)seconds % 60:00}");

    private static void Fact(UIView view, string label, string value, string detail) =>
        view.Column(["min-w-0 gap-0.5"], key: label, content: view =>
        {
            view.Text([Label], label);
            view.Text(["font-heading text-[30px] font-semibold leading-none tracking-tight lg:text-[38px]"], value);
            view.Text(["text-sm leading-snug text-muted-foreground"], detail);
        });

    private void ListDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-lg overflow-y-auto rounded-[20px]"], title: "Your rehearsals", description: "", open: _isList.Value, onOpenChange: async open => _isList.Value = open, content: view =>
        {
            view.Column(["gap-0"], content: view =>
            {
                Guest(view);

                foreach (var card in _list.Value)
                {
                    var scene = Scenes.Of(card.Scene);
                    var result = card.Outcome switch
                    {
                        nameof(Outcome.Deal) when scene != null && decimal.TryParse(card.Terms, NumberStyles.Number, CultureInfo.InvariantCulture, out var terms) => $"Deal at {scene.Say(terms)}",
                        nameof(Outcome.NoDeal) => "They walked away",
                        _ => "No deal yet",
                    };

                    view.Button([Button.GhostMd, "h-auto w-full justify-between gap-3 whitespace-normal rounded-none border-t border-border px-0 py-3 text-left hover:bg-transparent"], key: card.Id, onClick: () => OpenSavedAsync(card.Id), content: view =>
                    {
                        view.Column(["min-w-0 gap-0.5"], content: view =>
                        {
                            view.Text(["text-base font-semibold"], $"{scene?.Title ?? "A rehearsal"} · {result}");
                            view.Text(["text-sm font-normal text-muted-foreground"], card.MadeAt.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture) + " UTC" + (card.IsBranch ? " · from a moment of an earlier one" : "") + (card.IsShared ? " · shared by link" : ""));
                        });
                    });
                }
            });
        });

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto rounded-[20px]"], title: "About Dry Run", description: "", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
        {
            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-3 text-sm leading-relaxed text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "You rehearse a hard conversation aloud with an AI that plays the other side. The app's code keeps track of how patient the other side is, how much it trusts you and how far it will go, and allows only the moves that fit. The debrief counts what happened from the timed transcript.");
                    view.Text(["block"], "Your voice goes to Deepgram, which turns each stretch of speech into words and keeps neither the sound nor the words. This app keeps no sound at all.");
                    view.Text(["block"], "The words go to an open AI model that Groq runs, which writes the other side's lines. When a rehearsal ends, the words go once to an AI from Anthropic that Amazon runs in the EU or the US, which writes the comments. Neither company keeps the words or trains on them. Microsoft turns the lines into a voice and keeps none of them.");
                    view.Text(["block"], "What you write about yourself, and a whole debrief before it gets a link, is checked by OpenAI's safety model, which keeps nothing.");
                    view.Text(["block"], "Your transcripts and debriefs are saved for you alone. Nobody else sees one unless you share it by link. The app deletes a rehearsal when nobody has opened it for 90 days. It keeps your 30 newest: when you save one more, the oldest is deleted, one without a link first.");
                    view.Text(["block"], "“Try again” never changes a saved rehearsal. It starts a new one from that moment. Started from a debrief, that is one of the day's ten.");
                    view.Text(["block"], "A rehearsal lasts six minutes at most on its own clock, the microphone listens for 45 seconds at a time, and you can start ten rehearsals a day. “Delete my data” does not reset the day's counts. The people and companies are invented. The other side gives no legal, medical or financial advice: the app refuses a line that has words from those fields in it.");
                });

                view.AlertDialog(title: "Delete your data?", description: "All your rehearsals are deleted for good, with their debriefs and links.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data", key: "forget"));
            });
        });
}
