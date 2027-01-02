public partial class SmallClaimsApp
{
    // The felt of the two sides, as in frontend-node/src/lib/smallclaims/palette.ts
    private const string ClaimColor = "#E3A82B";
    private const string DefenceColor = "#3E7C59";
    private const string Ink = "#2B211A";
    private const string Cream = "#FFF8E8";

    private const string Stitched = "rounded-2xl border-2 border-dashed border-border";
    private const string Paper = "rounded-2xl border-2 border-dashed border-border bg-card p-4";

    private readonly ClientReactive<bool> _isFiling = new(false);

    private static string ColorOf(Side side) => side == Side.Claim ? ClaimColor : DefenceColor;

    private static string InkOn(Side side) => side == Side.Claim ? Ink : Cream;

    private void Render(UIView view)
    {
        if (_certificate.Value is { } certificate)
        {
            CertificatePage(view, certificate);
            return;
        }

        if (_isCertificateUnread.Value)
        {
            view.Column(["h-dvh w-full items-center justify-center gap-4 bg-background p-6 text-center"], content: view =>
            {
                view.Heading(["font-heading text-4xl"], text: "The certificate can't be read right now", level: 1);
                view.Text(["text-muted-foreground"], "It may well be there. Try again in a moment.");
                view.Button([Button.PrimaryLg, Stitched], "Try again", onClick: async () =>
                {
                    if (app.Clients[ReactiveScope.ClientId]?.Parameters.Verdict is { Length: > 0 and <= 40 } id)
                    {
                        await ShowCertificateAsync(ReactiveScope.ClientId, id);
                    }
                });
            });
            return;
        }

        if (_isCertificateGone.Value)
        {
            view.Column(["h-dvh w-full items-center justify-center gap-4 bg-background p-6 text-center"], content: view =>
            {
                view.Heading(["font-heading text-4xl"], text: "No certificate here", level: 1);
                view.Text(["text-muted-foreground"], "The certificate was deleted, or part of the link is missing.");
                view.Button([Button.PrimaryLg, Stitched], "To the court", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
            });
            return;
        }

        var trial = _trial.Value;
        var userId = ReactiveScope.UserId;

        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            view.Box(["absolute inset-x-0 top-0 h-[42dvh] md:inset-y-0 md:right-[420px] md:h-auto"], key: "scene", content: view => view.Courtroom(CourtOf(trial)));
            view.Column(["absolute inset-x-0 bottom-0 top-[42dvh] min-h-0 gap-3 border-t-4 border-dashed border-border bg-background p-4 md:left-auto md:top-0 md:w-[420px] md:border-l-4 md:border-t-0 md:p-5"], key: "panel", content: view =>
            {
                Header(view);

                if (_problem.Value is { } problem)
                {
                    view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null, key: "problem");
                }

                if (_refusal.Value is { } refusal)
                {
                    view.Row([Paper, "items-start gap-3"], key: "refusal", content: view =>
                    {
                        view.Icon(["mt-0.5 size-5 shrink-0 text-brand-secondary"], name: "feather");
                        view.Text(["min-w-0 flex-1 text-sm leading-snug"], refusal);
                        view.Button([Button.GhostSm, "-m-1 shrink-0"], ariaLabel: "Close", onClick: async () => _refusal.Value = null, content: b => b.Icon(["size-4"], name: "x"));
                    });
                }

                view.Column(["min-h-0 flex-1 gap-3 overflow-y-auto"], key: $"body-{trial.Number}-{trial.Phase}", content: view =>
                {
                    if (!InRoom)
                    {
                        Front(view);
                    }
                    else
                    {
                        Room(view, trial, userId);
                    }
                });
            });
            Dialogs(view);
        });
    }

    private CourtNodes.Court CourtOf(Trial trial)
    {
        var scene = _scene.Value;
        var step = trial.Step;
        var isWaiting = step != null && !trial.IsDone;
        var waiting = !isWaiting ? "" : step!.Kind == StepKind.Vote ? "jury" : step.IsForPerson && trial.PartyOf(step.Side) is { IsHouse: false } ? KeyOf(step.Side) : "";
        var label = scene.Speaker switch
        {
            "" => "",
            "claim" => NameOf(trial, Side.Claim),
            "defence" => NameOf(trial, Side.Defence),
            var key => new[] { Cast.Judge, Cast.Puff, Cast.Sly, Cast.Sock, Cast.Mitten }.FirstOrDefault(c => c.Key == key)?.Name ?? "",
        };
        var exhibit = _exhibit.Value;
        return new CourtNodes.Court(
            trial.Phase.ToString().ToLowerInvariant(), trial.Case?.Title ?? "Small Claims", scene.Speaker, label, scene.Words, scene.IsSpeaking, waiting,
            trial.Claimant == null ? "" : NameOf(trial, Side.Claim), trial.Claimant?.IsHouse ?? false, trial.Defendant == null ? "" : NameOf(trial, Side.Defence), trial.Defendant?.IsHouse ?? false,
            string.Join('\n', trial.Jury.Select(j => $"{j.Name}\t{(j.IsCharacter ? "p" : "f")}\t{(j.Vote == null ? "-" : trial.Verdict == null ? "v" : j.Vote == Side.Claim ? "c" : "d")}")),
            waiting.Length > 0 ? Math.Max(0, (trial.Ends - DateTimeOffset.UtcNow).TotalSeconds) : -1, step?.Seconds ?? 0, trial.Record.Count,
            scene.Stamp, scene.IsGood, scene.Beat, exhibit?.Address ?? "", exhibit?.Number ?? 0, _hasSound.Value && (OnStage || !HasStage), trial.Verdict is { Chore.Length: > 0 } verdict ? (int)verdict.Winner : -1);
    }

    private static string KeyOf(Side side) => side == Side.Claim ? "claim" : "defence";

    /// <summary>Whether a big screen is open in this room. It makes the court's sounds then, and the phones around it keep quiet.</summary>
    private bool HasStage => app.Clients.ConnectedIds.ToHashSet() is var connected && app.Clients.Any(c => connected.Contains(c.SessionId) && IsStage(c.Parameters));

    private void Header(UIView view) =>
        view.Row(["shrink-0 items-center gap-2"], key: "header", content: view =>
        {
            view.Heading(["min-w-0 flex-1 whitespace-nowrap font-heading text-lg leading-none md:text-2xl"], text: "Small Claims", level: 1);

            if (InRoom)
            {
                view.Text([$"shrink-0 rounded-lg px-2 py-1 font-heading text-base tracking-widest md:text-lg text-[{Cream}] bg-[{Ink}]"], app.SessionIdentity.Room!);
            }

            var hasSound = _hasSound.Value;
            view.Button([Button.GhostSm, "shrink-0"], ariaLabel: hasSound ? "Turn the sound off" : "Turn the sound on", tooltip: hasSound ? "Sound is on" : "Sound is off", onClick: async () => ToggleSound(), content: b => b.Icon(["size-5"], name: hasSound ? "volume-2" : "volume-x"));
            view.Button([Button.GhostSm, "shrink-0"], ariaLabel: "About and your data", tooltip: "About and your data", onClick: async () => _isAbout.Value = true, content: b => b.Icon(["size-5"], name: "ellipsis"));
        });

    private void Dialogs(UIView view)
    {
        view.Dialog(open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, title: "Small Claims", description: "A toy court for quarrels that don't matter.", key: "about", content: view =>
            view.Column(["gap-3 text-sm leading-snug"], content: view =>
            {
                view.Text([], "The court only hears silly quarrels between the people in the room. It refuses anything about health, money that is owed, love, real accusations and people who are not here.");
                view.Text([], "What you type or say is read by models of Google and OpenAI, and what you say into the microphone is written down by a model at Groq. The lawyers' voices come from Microsoft Azure. None of them trains on it. Sound is kept by nobody. To watch for abuse, Google keeps text that it flags for up to 90 days, and OpenAI keeps text for up to 30.");
                view.Text([], "A photo is looked at by models of Google and OpenAI before anybody else sees it. The court keeps it only in this room until the trial ends. To watch for abuse, Google may keep a photo that it flags for up to 90 days, and OpenAI may keep one for up to 30.");
                view.Text([], "The court keeps your name, the certificates of your trials and how much you used today and yesterday. Certificates that nobody opens for 90 days are deleted.");
                view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data", onClick: async () =>
                {
                    _isAbout.Value = false;
                    _isDeleting.Value = true;
                });
            }));

        view.Dialog(open: _isDeleting.Value, onOpenChange: async open => _isDeleting.Value = open, title: "Delete my data", key: "delete",
            description: "Your name and your certificates are deleted. A certificate you share with a friend stays for them, sealed: it no longer says who you were, what the quarrel was or who won. A trial you are a side of ends now.",
            footer: view =>
            {
                view.Button([Button.SecondaryMd], "Keep it", onClick: async () => _isDeleting.Value = false);
                view.Button([Button.OutlineErrorMd], "Delete", onClick: DeleteMineAsync);
            });
    }

    private void Front(UIView view)
    {
        view.Column(["gap-1"], key: "pitch", content: view =>
        {
            view.Heading(["font-heading text-3xl leading-tight md:text-4xl"], text: "Settle it in court", level: 2);
            view.Text(["text-muted-foreground"], "Bring a silly quarrel. Two puppet lawyers argue it, and your friends are the jury.");
        });
        Filing(view, "front");
        view.Row(["flex-wrap items-center gap-2 pt-1"], key: "join", content: view =>
        {
            view.TextField(["default", "w-32 uppercase"], bind: _codeDraft, placeholder: "Code", ariaLabel: "Code of a courtroom", maxLength: CodeLength, onSubmit: async _ => await EnterRoomAsync());
            view.Button([Button.SecondaryMd, Stitched], "Join", onClick: EnterRoomAsync);
        });
    }

    /// <summary>The names in the room, which a microphone would otherwise hear as words it knows better.</summary>
    private static string TalkHint(Trial trial) => string.Join(", ", new[] { "Small Claims" }.Concat(trial.SeatedNames).Concat(trial.Case?.Names ?? []).Distinct(StringComparer.OrdinalIgnoreCase));

    /// <summary>Where a quarrel is brought: said, typed, or one of the court's own.</summary>
    private void Filing(UIView view, string key)
    {
        Func<string, Task>? onTalk = _canTalk.Value ? async said =>
        {
            if (await HeardAsync())
            {
                await FileAsync(said);
            }
        } : null;
        view.Composer(["default", "w-full rounded-2xl border-2 border-dashed border-brand bg-card"], key: $"quarrel-{key}", placeholder: "What's the quarrel?", ariaLabel: "What's the quarrel?", busy: _isBusy.Value, maxRows: 3,
            sendLabel: "Bring it to court", onSubmit: FileAsync, onTalk: onTalk, talkHint: TalkHint(_trial.Value), talkModel: Listener,
            onCaptureStart: async capture => BeginTake(capture), onCaptureStop: async _ => EndTake());
        view.Row(["flex-wrap gap-2"], key: $"ready-{key}", content: view =>
        {
            // The front steps show a few, so that the way into a friend's room stays on a phone's screen
            for (var i = 0; i < (InRoom ? Ready.Cases.Count : 4); i++)
            {
                var number = i;
                view.Button([Button.SecondarySm, "rounded-full border-2 border-dashed border-border"], Ready.Cases[i].Case.Words, key: $"ready-{i}", disabled: _isBusy.Value, onClick: () => TakeReadyAsync(number));
            }
        });
    }

    private void Room(UIView view, Trial trial, string userId)
    {
        if (OnStage)
        {
            Stage(view, trial);
            return;
        }

        var isSeated = trial.IsSeated(userId) && NameOfUser(trial, userId).Length > 0;

        // After the verdict the sign over the bench still names the case, and a phone has room for the verdict
        if (trial.Case is { } tried && trial.Phase is not (Phase.Running or Phase.Done))
        {
            CaseCard(view, trial, tried);
        }

        if (!isSeated)
        {
            view.Button([Button.GhostSm, "shrink-0 self-start"], "Make this the big screen", key: "stage", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = app.SessionIdentity.Room, stage = 1 })));
        }

        if (!isSeated && trial.Phase != Phase.Empty)
        {
            view.Row(["flex-wrap items-center gap-2"], key: "name", content: view =>
            {
                view.TextField(["default", "h-12 min-w-40 flex-1 text-lg"], bind: _nameDraft, placeholder: "Your name", ariaLabel: "Your name", maxLength: Words.LongestName, onSubmit: async _ => await SitAsync());
                view.Button([Button.PrimaryLg, Stitched], "Take a seat", disabled: _isBusy.Value, onClick: SitAsync);
            });
        }

        switch (trial.Phase)
        {
            case Phase.Empty:
                view.Text(["text-muted-foreground"], key: "empty", text: "The court is in recess. Bring a quarrel.");
                Filing(view, "empty");
                break;

            case Phase.Lobby:
                Lobby(view, trial, userId, isSeated);
                break;

            case Phase.Running:
                Running(view, trial, userId);
                break;

            default:
                Done(view, trial, userId);
                break;
        }
    }

    /// <summary>The big screen: the court, how to get in with a phone, and who sits where. Besides the sound button and the menu that every page has, its only button is the way back to an ordinary page.</summary>
    private void Stage(UIView view, Trial trial)
    {
        var link = app.JoinUrl(new { room = app.SessionIdentity.Room });
        var jurors = trial.Jury.Where(j => !j.IsCharacter).ToList();

        if (trial.Phase == Phase.Running)
        {
            if (trial.Step is { } step)
            {
                StepLine(view, trial, step);
            }

            if (_lawyersNote.Value is { } running)
            {
                view.Text(["shrink-0 text-sm text-muted-foreground"], key: "note", text: running);
            }

            Transcript(view, trial);
            view.Row([Paper, "shrink-0 items-center gap-3"], key: "join-small", content: view =>
            {
                view.Box(["shrink-0 rounded-lg bg-white p-1"], content: view => view.QR(["size-20"], value: link, size: 160, alt: "Join the jury with a phone"));
                view.Column(["min-w-0 flex-1 gap-0.5"], content: view =>
                {
                    view.Text(["text-sm text-muted-foreground"], "Join the jury");
                    view.Text(["font-heading text-3xl leading-none tracking-widest"], app.SessionIdentity.Room!);
                });
            });
        }
        else
        {
            if (trial.Phase == Phase.Done && trial.Verdict is { } verdict)
            {
                VerdictCard(view, trial, verdict);
            }
            else if (trial.Case is { } tried)
            {
                CaseCard(view, trial, tried);
            }

            view.Column([Paper, "shrink-0 items-center gap-2 text-center"], key: "join", content: view =>
            {
                view.Heading(["font-heading text-2xl leading-none"], text: trial.Phase == Phase.Empty ? "Bring a quarrel" : trial.Phase == Phase.Done ? "Next case" : trial.Defendant == null ? "Take the other side" : "Join the jury", level: 2);
                view.Box(["rounded-xl bg-white p-2"], content: view => view.QR(["size-44"], value: link, size: 352, alt: "Join with a phone"));
                view.Text(["text-sm text-muted-foreground"], "Scan with a phone, or type the code on the court's first page");
                view.Text(["font-heading text-5xl leading-none tracking-widest"], app.SessionIdentity.Room!);
            });

            if (jurors.Count > 0)
            {
                view.Row(["shrink-0 flex-wrap items-center gap-2"], key: "jury", content: view =>
                {
                    view.Text(["text-sm text-muted-foreground"], "Jury");

                    foreach (var juror in jurors)
                    {
                        view.Text(["rounded-full bg-muted px-2.5 py-0.5 text-sm font-bold"], key: juror.Id, text: juror.Name);
                    }
                });
            }

            if (trial.Phase == Phase.Lobby)
            {
                view.Text(["shrink-0 leading-snug text-muted-foreground"], key: "how", text: Rules.Missing(trial) is [var missing, ..] ? $"{missing} has to sit down before the trial can start." : trial.Defendant == null ? "The other side sits down, or the trial starts against a puppet." : "The two sides start the trial from their phones.");
            }

            if (_lawyersNote.Value is { } note)
            {
                view.Text(["shrink-0 text-sm text-muted-foreground"], key: "note", text: note);
            }

            Record(view, trial);
        }

        view.Button([Button.GhostSm, "shrink-0 self-start"], "Take a seat on this screen", key: "unstage", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = app.SessionIdentity.Room })));
    }

    private static string NameOfUser(Trial trial, string userId) => trial.SideOf(userId) is { } side ? trial.PartyOf(side)!.Name : trial.JurorOf(userId)?.Name ?? "";

    private static void CaseCard(UIView view, Trial trial, Case tried) =>
        view.Column([Paper, "shrink-0 gap-3"], key: "case", content: view =>
        {
            view.Heading(["font-heading text-2xl leading-tight"], text: tried.Title, level: 2);

            foreach (var side in new[] { Side.Claim, Side.Defence })
            {
                view.Row(["items-start gap-2"], key: KeyOf(side), content: view =>
                {
                    view.Text([$"mt-0.5 shrink-0 rounded-full px-2.5 py-0.5 text-sm font-bold text-[{InkOn(side)}] bg-[{ColorOf(side)}]"], trial.PartyOf(side) is { Name.Length: > 0 } party ? party.Name : "Empty seat");
                    view.Text(["min-w-0 flex-1 leading-snug"], tried.PositionOf(side));
                });
            }
        });

    private void Lobby(UIView view, Trial trial, string userId, bool isSeated)
    {
        var side = trial.SideOf(userId);
        var jurors = trial.Jury.Where(j => !j.IsCharacter).ToList();

        if (jurors.Count > 0)
        {
            view.Row(["flex-wrap items-center gap-2"], key: "jury", content: view =>
            {
                view.Text(["text-sm text-muted-foreground"], "Jury");

                foreach (var juror in jurors)
                {
                    view.Text(["rounded-full bg-muted px-2.5 py-0.5 text-sm font-bold"], key: juror.Id, text: juror.Name);
                }
            });
        }

        if (_lawyersNote.Value is { } note)
        {
            view.Text(["text-sm text-muted-foreground"], key: "note", text: note);
        }

        if (side != null && isSeated)
        {
            var isAlone = trial.Claimant == null || trial.Defendant == null;
            var isAway = OtherSideIsAway(trial, userId) != null;
            var reason = Rules.WhyNotStart(trial, userId, isAlone);
            view.Row(["flex-wrap items-center gap-2"], key: "start", content: view =>
            {
                view.Button([Button.PrimaryLg, Stitched, "h-14 flex-1 font-heading text-xl"], isAlone ? "Start against a puppet" : "Start the trial", disabled: reason != null, disabledReason: reason, onClick: () => StartAsync(isAlone));

                if (isAway)
                {
                    view.Button([Button.SecondaryLg, Stitched, "h-14"], "Start against a puppet", onClick: () => StartAsync(true));
                }
                else if (!isAlone)
                {
                    view.Button([Button.SecondaryLg, Stitched, "h-14"], "Swap sides", onClick: async () => Swap());
                }
            });

            // A phone shows no tooltip, and a name that the microphone misheard would otherwise leave the room stuck without a word
            if (reason != null)
            {
                view.Text(["text-sm leading-snug text-muted-foreground"], key: "why-not", text: reason);
            }

            if (Rules.Missing(trial) is [var missing, ..])
            {
                var others = trial.SeatedNames.Where(n => Rules.WhyNotRename(trial, userId, missing, n) == null).Take(6).ToList();

                if (others.Count > 0)
                {
                    view.Row(["flex-wrap items-center gap-2"], key: "rename", content: view =>
                    {
                        view.Text(["text-sm text-muted-foreground"], $"Is {missing} here under another name?");

                        foreach (var other in others)
                        {
                            view.Button([Button.SecondarySm, "rounded-full border-2 border-dashed border-border"], $"{missing} is {other}", key: other, onClick: async () => Rename(missing, other));
                        }
                    });
                }
            }
        }
        else if (isSeated && Rules.WhyNotDefend(trial, userId) == null)
        {
            view.Button([Button.PrimaryLg, Stitched, "h-14 font-heading text-xl"], "Take the other side", key: "defend", onClick: async () => Defend());
        }
        else if (isSeated)
        {
            view.Text(["text-muted-foreground"], key: "wait", text: "You are in the jury. The two sides start the trial.");
        }

        Record(view, trial);
        Invite(view, trial);

        if (side != null)
        {
            if (_isFiling.Value)
            {
                Filing(view, "lobby");
            }
            else
            {
                view.Button([Button.GhostSm, "self-start"], "Another case", key: "another", onClick: async () => _isFiling.Value = true);
            }
        }
    }

    private void Invite(UIView view, Trial trial)
    {
        var link = app.JoinUrl(new { room = app.SessionIdentity.Room });
        view.Row([Paper, "shrink-0 items-center gap-4"], key: "invite", content: view =>
        {
            view.Box(["hidden shrink-0 rounded-lg bg-white p-1.5 md:block"], content: view => view.QR(["size-24"], value: link, size: 128, alt: "Join with a phone"));
            view.Column(["min-w-0 flex-1 gap-1"], content: view =>
            {
                view.Text(["text-sm text-muted-foreground"], trial.Defendant == null ? "Send this to the other side" : "Friends who open this are the jury");
                view.CopyField(link, clamp: true, style: ["default", "w-full min-w-0"]);
            });
        });
    }

    private void Defend()
    {
        lock (_gate)
        {
            if (Rules.WhyNotDefend(_trial.Value, ReactiveScope.UserId) is { } reason)
            {
                throw new UserException(reason);
            }

            _trial.Value = Rules.Defend(_trial.Value, ReactiveScope.UserId);
        }

        CountWins();
    }

    /// <summary>How the two sides have done against each other so far, when they have met before.</summary>
    private void Record(UIView view, Trial trial)
    {
        if (_tally.Value is not { } tally || tally.FirstWins + tally.SecondWins == 0 || trial.Claimant is not { } claimant || trial.Defendant is not { } defendant)
        {
            return;
        }

        var isSame = tally.First == claimant.UserId && tally.Second == defendant.UserId;

        if (isSame || (tally.First == defendant.UserId && tally.Second == claimant.UserId))
        {
            var (claimWins, defenceWins) = isSame ? (tally.FirstWins, tally.SecondWins) : (tally.SecondWins, tally.FirstWins);
            view.Row(["shrink-0 flex-wrap items-center gap-2"], key: "tally", content: view =>
            {
                view.Text(["text-sm text-muted-foreground"], "Between these two");
                view.Text(["font-heading text-lg leading-none"], $"{claimant.Name} {claimWins} – {defenceWins} {defendant.Name}");
            });
        }
    }

    private void Running(UIView view, Trial trial, string userId)
    {
        var step = trial.Step;
        var side = trial.SideOf(userId);

        if (step != null)
        {
            StepLine(view, trial, step);
        }

        if (step is { IsForPerson: true } && !trial.IsDone && side == step.Side)
        {
            Statement(view, trial, step);
        }
        else if (step?.Kind == StepKind.Vote && !trial.IsDone && trial.JurorOf(userId) is { } juror)
        {
            view.Column(["shrink-0 gap-2"], key: "vote", content: view =>
            {
                foreach (var choice in new[] { Side.Claim, Side.Defence })
                {
                    view.Button([$"min-h-16 w-full flex-col items-start justify-center gap-0.5 whitespace-normal rounded-2xl border-2 border-dashed px-4 py-2 text-left text-[{InkOn(choice)}] bg-[{ColorOf(choice)}]", juror.Vote == choice ? $"border-[{Ink}] ring-4 ring-[{Ink}]" : "border-white/60", juror.Vote != null && juror.Vote != choice ? "opacity-50" : ""],
                        key: KeyOf(choice), onClick: async () => Vote(choice), content: view =>
                        {
                            view.Text(["block text-sm font-bold opacity-80"], NameOf(trial, choice));
                            view.Text(["block text-lg font-bold leading-snug"], trial.Case!.PositionOf(choice));
                        });
                }
            });
        }
        else if (!OnStage && trial.IsSeated(userId) && step?.Kind is not (StepKind.Summing or StepKind.Vote or StepKind.Verdict))
        {
            var reason = Rules.WhyNotObject(trial, userId);
            var left = Rules.ObjectionsLeft(trial, userId);
            view.Button([Button.PrimaryLg, Stitched, "h-16 w-full shrink-0 font-heading text-2xl"], left > 0 ? $"Objection!  {new string('●', left)}" : "Objection!", key: "object", disabled: reason != null, disabledReason: reason, onClick: async () => RaiseObjection());
        }

        if (_lawyersNote.Value is { } note)
        {
            view.Text(["shrink-0 text-sm text-muted-foreground"], key: "note", text: note);
        }

        Transcript(view, trial);

        if (side != null)
        {
            view.Button([Button.GhostSm, "shrink-0 self-start"], "End the trial", key: "stop", onClick: async () => StopTrial());
        }
    }

    private static void StepLine(UIView view, Trial trial, Step step) =>
        view.Row(["shrink-0 items-center gap-2"], key: "step", content: view =>
        {
            view.Text(["font-heading text-xl leading-none"], StepName(step));

            if (step.Kind is not (StepKind.Call or StepKind.Summing or StepKind.Vote or StepKind.Verdict))
            {
                view.Text([$"rounded-full px-2.5 py-0.5 text-sm font-bold text-[{InkOn(step.Side)}] bg-[{ColorOf(step.Side)}]"], step.IsForPerson ? NameOf(trial, step.Side) : Cast.LawyerOf(step.Side).Name);
            }
        });

    private static string StepName(Step step) => step.Kind switch
    {
        StepKind.Opening => "Opening",
        StepKind.Evidence or StepKind.Present => "Evidence",
        StepKind.Question or StepKind.Answer or StepKind.Retort => "Cross-examination",
        StepKind.LastWord => "Last word",
        StepKind.Closing => "Closing",
        StepKind.Summing => "The judge sums up",
        StepKind.Vote => "The jury votes",
        StepKind.Verdict => "The verdict",
        _ => "Order in court",
    };

    private void Statement(UIView view, Trial trial, Step step)
    {
        var isEvidence = step.Kind == StepKind.Evidence;
        var ask = isEvidence ? "Your evidence, in a sentence" : step.Kind == StepKind.LastWord ? "Your last word, in a sentence" : "Answer the question aloud";
        // A microphone that was held past the end of the turn has been heard, and is not offered again in this turn
        Func<string, Task>? onTalk = _canTalk.Value && !trial.IsCut ? SubmitSpokenAsync : null;

        view.Column(["shrink-0 gap-2"], key: $"say-{trial.At}", content: view =>
        {
            if (step.Kind == StepKind.Answer && trial.Record.LastOrDefault(e => e.Kind == StepKind.Question) is { } question)
            {
                view.Text(["font-bold leading-snug"], question.Words);
            }

            // Whoever holds the microphone when the clock runs out gets a moment more. Then the court closes the microphone and takes what it has heard
            view.Composer(["default", "w-full rounded-2xl border-2 border-dashed border-brand bg-card"], key: "statement", placeholder: ask, ariaLabel: ask, busy: _isBusy.Value, maxRows: 3, autoFocus: true, onSubmit: SubmitAsync, onTalk: onTalk,
                talkHint: TalkHint(trial), talkModel: Listener, onValueChange: async typed =>
                {
                    // Every letter typed near the end of the turn keeps it open a few seconds longer, so somebody who is typing when the clock runs out can finish
                    if (typed.Length > 0)
                    {
                        HearOut(ReactiveScope.UserId);
                    }
                },
                onCaptureStart: async capture =>
                {
                    BeginTake(capture);
                    Speak(ReactiveScope.UserId);
                },
                onCaptureStop: async _ =>
                {
                    EndTake();
                    LetGo(ReactiveScope.UserId);
                });

            if (isEvidence)
            {
                view.Row(["flex-wrap items-center gap-3"], content: view =>
                {
                    view.FileUpload([Button.SecondaryMd, Stitched, "cursor-pointer gap-2"], key: "photo", accept: ["image/*"], maxFileSize: LargestUpload, ariaLabel: "A photo as an exhibit", disabled: _isBusy.Value,
                        maxImageDimension: 1280, imageQuality: 0.85, imageFormat: UploadImageFormat.Jpeg,
                        onValidationError: async args => _refusal.Value = args.Size > LargestUpload ? "That file is too large. Choose a photo under 25 MB." : "That file isn't a photo this page can read. Use a JPEG or PNG.",
                        onUploadError: async _ => _refusal.Value = "The photo didn't arrive. Try again.",
                        onUploadStart: async _ =>
                        {
                            // A photo that starts near the end of the turn is waited for, for a few seconds
                            HearOut(ReactiveScope.UserId);
                            return true;
                        },
                        onUploadComplete: async args =>
                        {
                            if (args.LocalTempFilePath is { } path)
                            {
                                byte[] photo;

                                try
                                {
                                    photo = await File.ReadAllBytesAsync(path);
                                }
                                finally
                                {
                                    // Also when it could not be read: a photo stays in no file
                                    File.Delete(path);
                                }

                                try
                                {
                                    await ExhibitAsync(photo);
                                }
                                catch (UserException refused)
                                {
                                    // The upload itself went well, so the page has to say it here
                                    _refusal.Value = refused.Message;
                                }
                            }
                        },
                        content: inside => inside.Row(["items-center gap-2"], content: row =>
                        {
                            row.Icon(["size-5"], name: "camera");
                            row.Text(["whitespace-nowrap"], "Photo exhibit");
                        }));
                    view.Checkbox(bind: _isMe, label: "It's a photo of me", key: "is-me");
                });
            }
        });
    }

    /// <summary>What the reporter has typed, the newest at the bottom.</summary>
    private static void Transcript(UIView view, Trial trial) =>
        view.ScrollArea(["min-h-24 flex-1 rounded-2xl border-2 border-dashed border-border bg-card"], autoScroll: true, autoScrollKey: trial.Record.Count, key: "record", content: view =>
            view.Column(["gap-2.5 p-3"], content: view =>
            {
                foreach (var entry in trial.Record)
                {
                    view.Column(["gap-0.5"], key: $"e{entry.Id}", content: view =>
                    {
                        view.Row(["items-center gap-2"], content: view =>
                        {
                            var who = entry.By == Speaker.Judge ? Cast.Judge.Name : entry.By == Speaker.Lawyer ? Cast.LawyerOf(entry.Side!.Value).Name : NameOf(trial, entry.Side!.Value);
                            view.Text([entry.Side is { } side ? $"rounded-full px-2 text-xs font-bold text-[{InkOn(side)}] bg-[{ColorOf(side)}]" : $"rounded-full px-2 text-xs font-bold text-[{Cream}] bg-[{Ink}]"], who);

                            if (entry.IsStruck)
                            {
                                view.Text(["text-xs font-bold uppercase tracking-wide text-brand-secondary"], "Struck");
                            }
                        });
                        view.Text(["text-sm leading-snug", entry.IsStruck ? "text-muted-foreground line-through" : ""], entry.Words);
                    });
                }
            }));

    private void Done(UIView view, Trial trial, string userId)
    {
        if (trial.Verdict is not { } verdict)
        {
            return;
        }

        VerdictCard(view, trial, verdict);

        if (_certificateId.Value is { } id)
        {
            var link = app.JoinUrl(new { verdict = id });
            view.Row(["shrink-0 items-center gap-2"], key: "certificate", content: view =>
            {
                view.CopyField(link, label: "The certificate", clamp: true, style: ["default", "min-w-0 flex-1"]);
                view.Button([Button.SecondaryMd, Stitched, "self-end"], "Open", onClick: () => ClientFunctions.OpenExternalUrlAsync(link));
            });
        }

        Record(view, trial);
        view.Text(["pt-1 text-muted-foreground"], key: "next", text: "Next case");
        Filing(view, "done");
    }

    private static void VerdictCard(UIView view, Trial trial, Verdict verdict)
    {
        var (winner, loser) = (NameOf(trial, verdict.Winner), NameOf(trial, Rules.Other(verdict.Winner)));
        view.Column([Paper, "shrink-0 gap-2"], key: "verdict", content: view =>
        {
            view.Row(["items-center gap-2"], content: view =>
            {
                view.Heading(["min-w-0 flex-1 font-heading text-3xl leading-none"], text: $"{winner} wins", level: 2);
                view.Text([$"shrink-0 rounded-full px-2.5 py-0.5 font-bold text-[{InkOn(verdict.Winner)}] bg-[{ColorOf(verdict.Winner)}]"], $"{Math.Max(verdict.ForClaim, verdict.ForDefence)} – {Math.Min(verdict.ForClaim, verdict.ForDefence)}");
            });

            if (verdict.ByJudge)
            {
                view.Text(["text-sm text-muted-foreground"], "The jury was split, so the judge decided.");
            }

            view.Text(["text-lg leading-snug"], $"{loser} {verdict.Chore}.");

            if (trial.Record.FirstOrDefault(e => e.Id == verdict.BestLine) is { } best)
            {
                view.Text(["pt-1 text-sm text-muted-foreground"], $"Best line, by {Cast.LawyerOf(best.Side!.Value).Name}");
                view.Text(["italic leading-snug"], $"“{best.Words}”");
            }
        });
    }
}
