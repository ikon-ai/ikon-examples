// The conversation is on the left and what was made fills the rest (above the conversation on a phone, once
// something is made). One word under each message says what the AI did with it. Each person's page is drawn
// from lists the browsers cannot read themselves, so it holds only what that person may see.
public partial class AgoraApp
{
    private static readonly string[] PersonInk = ["text-orange-700", "text-emerald-700", "text-sky-700", "text-rose-700", "text-amber-700", "text-teal-700"];

    private static readonly (string Label, string Ask)[] Ideas =
    [
        ("A page", "Make a landing page for a company that repairs wind turbines with climbing robots"),
        ("A 3D game", "Make a small 3D game about stacking stones by the sea"),
        ("A painting", "Paint a harbour at dawn with fog and one red boat"),
        ("A plan", "Write a one-page plan for moving our office without a day of downtime"),
    ];

    // Where a person's name was kept before agora_names. It is only read, to move a name over when its person joins
    // a room, and cleared. The platform finds the stored values by this field's name and place, so both stay.
    private readonly PersistentGlobalUserReactive<string> _name = new("");
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string> _draft = new("");
    private readonly ClientReactive<Panel> _panel = new(Panel.None);
    private readonly ClientReactive<string?> _open = new(null);
    private readonly ClientReactive<bool> _full = new(false);
    private readonly ClientReactive<string?> _why = new(null);
    // The version a person picked of one made thing. Every other thing shows its newest version
    private readonly ClientReactive<(string Document, int Version)?> _version = new(null);
    private readonly ClientReactive<string?> _problem = new(null);
    // Something the person should know that is not a failure, such as that their day is used up
    private readonly ClientReactive<string?> _note = new(null);

    private enum Panel
    {
        None,
        Invite,
        About,
        ForgetMe,
        DeleteRoom,
    }

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F6F0E8",
        ["foreground"] = "#27211C",
        ["card"] = "#FFFCF8",
        ["muted"] = "#EBE2D6",
        ["muted-foreground"] = "#75695E",
        ["border"] = "#E0D5C7",
        ["primary"] = "#27211C",
        ["primary-foreground"] = "#FFFCF8",
        ["font-sans"] = "Poppins",
        ["font-body"] = "Poppins",
        ["font-heading"] = "Poppins",
    });

    private void RenderRoot()
    {
        UI.Root([Page.Default], content: view =>
        {
            RenderAbout(view);

            if (_note.Value is { } note)
            {
                view.Column(["fixed top-16 inset-x-0 z-50 items-center px-4"], content: c =>
                    c.Alert(note, tone: SemanticTone.Info, style: ["default", "max-w-md"], onDismiss: async () => _note.Value = null));
            }

            if (!InRoom)
            {
                RenderStart(view);
                return;
            }

            view.Column(["h-dvh min-h-0 bg-background text-foreground"], content: page =>
            {
                // What was made can fill the screen, which a game on a phone needs
                var full = _full.Value && Shown().Count > 0;

                if (!full)
                {
                    RenderHeader(page);
                }

                page.Column(["flex-1 min-h-0 md:flex-row"], content: body =>
                {
                    if (full)
                    {
                        body.Column(["flex-1 min-h-0"], content: RenderMade);
                        return;
                    }

                    body.Column(["order-2 md:order-1 flex-1 min-h-0 md:flex-none md:w-[400px] md:border-r md:border-border"], content: RenderTalk);
                    body.Column(["order-1 md:order-2 min-h-0 md:flex-1 md:h-auto", Shown().Count == 0 ? "hidden md:flex" : "h-[46%]"], content: RenderMade);
                });
            });

            if (_problem.Value is { } problem)
            {
                view.Column(["fixed top-16 inset-x-0 z-50 items-center px-4"], content: c =>
                    c.Alert(problem, tone: SemanticTone.Error, style: ["default", "max-w-md"], onDismiss: async () => _problem.Value = null));
            }
        });
    }

    private void RenderStart(UIView view)
    {
        view.Column([Layout.Page, "min-h-dvh justify-center gap-10 py-10"], content: page =>
        {
            page.Column(["gap-3 max-w-2xl"], content: c =>
            {
                c.Heading(["text-4xl md:text-6xl font-semibold tracking-tight"], text: "Make things together", level: 1);
                c.Text(["text-lg text-muted-foreground"], "Say what you want. The AI makes it while you watch, and changes course when you speak up.");
            });
            page.Box(["grid sm:grid-cols-2 gap-3 max-w-3xl"], content: grid =>
            {
                foreach (var (label, ask) in Ideas)
                {
                    grid.Button([Button.OutlineLg, "h-auto justify-start border-border rounded-2xl text-left whitespace-normal p-5 bg-card"], key: label, onClick: () => OpenRoomAsync(ask), content: b =>
                        b.Column(["gap-1 items-start"], content: words =>
                        {
                            words.Text(["text-sm text-muted-foreground"], label);
                            words.Text(["font-medium"], ask);
                        }));
                }
            });
            page.Row(["flex-wrap items-center gap-3"], content: row =>
            {
                row.Button([Button.PrimaryLg], "Empty room", onClick: () => OpenRoomAsync(null));
                row.Button([Button.GhostLg], "About and your data", onClick: async () => _panel.Value = Panel.About);
            });
        });
    }

    private Task OpenRoomAsync(string? ask)
    {
        var room = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        return ClientFunctions.NavigateToAsync(ask is null ? app.JoinUrl(new { room }) : app.JoinUrl(new { room, ask }));
    }

    private void RenderHeader(UIView view)
    {
        view.Row(["shrink-0 items-center justify-between gap-4 px-4 md:px-6 py-3 border-b border-border"], content: row =>
        {
            row.Row(["min-w-0 gap-4 items-center"], content: left =>
            {
                left.Heading(["text-xl font-semibold tracking-tight"], text: "Agora", level: 1);
                left.Row(["min-w-0 gap-3 overflow-hidden"], content: people =>
                {
                    foreach (var user in _here.Values.Distinct())
                    {
                        people.Text(["text-sm truncate", Ink(NameOf(user))], key: user, text: NameOf(user));
                    }
                });
            });
            row.Row(["shrink-0 items-center gap-1"], content: actions =>
            {
                actions.Button([Button.GhostMd], icon: "info", ariaLabel: "About and your data", onClick: async () => _panel.Value = Panel.About);
                actions.Button([Button.OutlineMd], "Invite", onClick: async () =>
                {
                    _nameDraft.Value = ReactiveScope.UserIdOrNull is { } me && !NameOf(me).StartsWith("Guest ", StringComparison.Ordinal) ? NameOf(me) : "";
                    _panel.Value = Panel.Invite;
                });
            });
        });

        var url = app.JoinUrl(new { room = app.SessionIdentity.Room });
        view.Dialog(open: _panel.Value == Panel.Invite, onOpenChange: async open => _panel.Value = open ? Panel.Invite : Panel.None, title: "Invite",
            description: "Anyone with the link sees everything said and made here.",
            content: dialog => dialog.Column(["gap-5"], content: c =>
            {
                c.Box(["self-center rounded-xl bg-white p-3"], content: b => b.QR(value: url, size: 160));
                c.CopyField(url, label: "Link");
                c.TextField(bind: _nameDraft, label: "Your name", maxLength: Typed.LongestName);
                c.Text(["text-xs text-muted-foreground"], "A name is checked before the others see it.");
            }),
            footer: footer => footer.Button([Button.PrimaryMd], "Done", onClick: () => SetNameAsync(_nameDraft.Value)));
    }

    /// <summary>Takes a typed name once it passed the check. Until then the others see the person as a guest.</summary>
    private async Task SetNameAsync(string typed)
    {
        var (client, user) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (Typed.Line(typed) is not { } name || name == NameOf(user))
        {
            _panel.SetFor(client, Panel.None);
            return;
        }

        // A deletion that comes while the name is checked takes the name with it
        var began = Said.Now;

        if (await TakeAsync(user, Use.Name) is { } enough)
        {
            throw new UserException(enough);
        }

        switch (await Guard.CheckAsync(name))
        {
            case Fit.Refused:
                throw new UserException("That name can't be used here. Try another one.");

            case Fit.NotChecked:
                throw new UserException("Your name couldn't be checked just now, so the others don't see it yet. Try again in a moment.");
        }

        _panel.SetFor(client, Panel.None);

        if (!await KeepNameAsync(user, name, began) || IsGoneHere(user, began))
        {
            _note.SetFor(client, "You deleted your data while the name was checked, so the name was not kept.");
            return;
        }

        _fitNames[user] = name;
        _people[user] = name;
        _problem.SetFor(client, null);
    }

    /// <summary>Shows a person under the name they gave in another room, once it passed the check in this one.</summary>
    private async Task UseOwnNameAsync(string user)
    {
        var began = Said.Now;
        var isOld = false;

        if (Typed.Line(await StoredNameAsync(user)) is not { } name)
        {
            // A name from before agora_names is checked like any other, moved over, and cleared from where it was
            await _name.LoadForAsync(user);

            if (Typed.Line(_name.ValueFor(user)) is not { } old)
            {
                return;
            }

            (name, isOld) = (old, true);
        }

        if (isOld || !(_fitNames.TryGetValue(user, out var known) && known == name))
        {
            if (await TakeAsync(user, Use.Join) is not null)
            {
                return;
            }

            var fit = await Guard.CheckAsync(name);

            if (isOld && fit != Fit.NotChecked)
            {
                // Checked now: a name that passed is kept the new way below, and one that was refused is not kept at all
                _name.ClearFor(user);
            }

            if (fit != Fit.Fine)
            {
                return;
            }
        }

        // Not when they deleted their data while the name was checked
        if (isOld ? !await KeepNameAsync(user, name, began) : await DeletedSinceAsync(user, began))
        {
            return;
        }

        if (!IsGoneHere(user, began) && _here.Values.Contains(user))
        {
            _fitNames[user] = name;
            _people[user] = name;
        }
    }

    private string NameOf(string user) => _people.TryGetValue(user, out var name) ? name : "Guest";

    // The next free guest name. People who left keep theirs, so their messages still say who wrote them.
    private string GuestName()
    {
        for (var number = _people.Count + 1; ; number++)
        {
            if (!_people.Values.Contains($"Guest {number}"))
            {
                return $"Guest {number}";
            }
        }
    }

    private void RenderAbout(UIView view)
    {
        view.Dialog(["default", "sm:max-w-lg"], open: _panel.Value == Panel.About, onOpenChange: async open => _panel.Value = open ? Panel.About : Panel.None, title: "About Agora",
            content: dialog => dialog.Column(["gap-3 text-sm"], content: c =>
            {
                c.Text(["block"], "Agora is a room where people say what they want and an AI makes it. Everyone with a room's link sees what is said and made in it.");
                c.Text(["block"], "What you write and attach goes to an AI model at Anthropic, which answers and makes the things, to a small model reached through OpenRouter, which decides when the AI speaks, and to a check at OpenAI. None of them trains on it. Anthropic keeps it for up to 30 days, or up to two years when its own abuse check flags it. The model reached through OpenRouter may keep it too, for as long as whoever runs it decides. The check at OpenAI keeps nothing.");
                c.Text(["block"], "Names, messages and everything the AI says or makes are checked before the others in the room see them. A message of yours that doesn't pass stays on your own page only. A name, an answer of the AI or a made thing that doesn't pass is shown to nobody. None of them is kept.");
                c.Text(["block"], "The pages and games the AI makes run closed off from the app: they can't read it, and they are kept from loading or sending anything over the internet. We test that in Chrome, not in every browser, and a browser can have a way out that we don't know of. So don't type passwords or other secrets into something made here.");
                c.Text(["block"], $"A room keeps its messages and what was made until nobody has used it for {Forgetting.KeptUnused.TotalDays:0} days. Your name is kept until you have joined no room for that long. What is deleted stays in a backup of the database for seven more days. One person can send {Allowance.Most(Use.Message)} messages and have {Allowance.Most(Use.Version)} versions made in a day, and a room makes {Allowance.WorksAtOnce} things at a time.");
                c.Row(["flex-wrap gap-2 pt-1"], content: row =>
                {
                    row.Button([Button.OutlineErrorSm], "Delete my data", key: "forget", onClick: async () => _panel.Value = Panel.ForgetMe);

                    if (InRoom && WhyNotDeleteRoom(ReactiveScope.UserIdOrNull) is null)
                    {
                        row.Button([Button.OutlineErrorSm], "Delete this room", key: "room", onClick: async () => _panel.Value = Panel.DeleteRoom);
                    }
                });
            }));

        view.OnlyHumansAct(view => view.AlertDialog(["default", "sm:max-w-md"], title: "Delete your data?",
            description: "Your messages in every room, what the AI answered you, the things made at your request and your name are deleted. What others asked for stays, and so does today's count of what you used, until tomorrow. A backup of the database holds what was deleted for seven more days.",
            open: _panel.Value == Panel.ForgetMe, onOpenChange: async open => _panel.Value = open ? Panel.ForgetMe : Panel.None,
            cancelLabel: "Cancel", actionLabel: "Delete my data", destructive: true, onAction: ForgetMeAsync));

        view.OnlyHumansAct(view => view.AlertDialog(["default", "sm:max-w-md"], title: "Delete this room?",
            description: "Everything said and made in this room is deleted, for everybody in it. The link then opens an empty room. A backup of the database holds what was deleted for seven more days.",
            open: _panel.Value == Panel.DeleteRoom, onOpenChange: async open => _panel.Value = open ? Panel.DeleteRoom : Panel.None,
            cancelLabel: "Keep it", actionLabel: "Delete the room", destructive: true, onAction: DeleteRoomAsync));
    }

    private static string Ink(string name) => PersonInk[name.Sum(letter => letter) % PersonInk.Length];

    private void RenderTalk(UIView view)
    {
        view.ScrollArea(autoScroll: true, autoScrollKey: Said.Lines, rootStyle: ["flex-1 min-h-0"], content: scroll =>
        {
            scroll.Column(["gap-5 px-4 md:px-6 py-5"], content: list =>
            {
                var viewer = ReactiveScope.UserIdOrNull;
                var waiting = _waiting.Where(w => Watching.SeesWaiting(w, viewer)).ToList();

                if (Said.Lines.Count == 0 && waiting.Count == 0)
                {
                    list.Text(["text-2xl leading-snug text-muted-foreground"], "What shall we make?");
                }

                foreach (var line in Said.Lines)
                {
                    RenderLine(list, line);
                }

                foreach (var message in waiting)
                {
                    RenderWaiting(list, message);
                }
            });
        });

        RenderComposer(view);
    }

    private void RenderLine(UIView view, RoomLine line)
    {
        switch (line.Kind)
        {
            case LineKind.Person:
                view.Column(["gap-0.5"], key: line.Id, content: c =>
                {
                    c.Text(["text-sm font-medium", Ink(line.Who)], line.Who);
                    c.Text(["leading-relaxed whitespace-pre-wrap break-words"], line.Text);

                    if (line.Files is { Count: > 0 } files)
                    {
                        c.Text(["text-sm text-muted-foreground"], string.Join(" · ", files));
                    }

                    if (line.ReplyState is { } state)
                    {
                        // Pressing the word says, in one sentence, why the AI did that
                        var open = _why.Value == line.Id;
                        c.Box(["self-start cursor-pointer"], ariaLabel: "Why", onClick: async () => _why.Value = open ? null : line.Id, content: b =>
                            b.Text(["text-xs", state == ReplyState.Steered ? "text-foreground font-medium" : "text-muted-foreground"], open && line.Why is { } why ? $"{state} · {why}" : state.ToString()));
                    }
                });
                break;

            case LineKind.Work when line.Links is [var id]:
                view.Row(["min-w-0"], key: line.Id, content: row =>
                    row.Button([Button.GhostSm, "min-w-0 max-w-full px-0 text-muted-foreground"], onClick: async () => _open.Value = id, content: b => b.Text(["min-w-0 truncate"], line.Text)));
                break;

            default:
                view.Column(["gap-0.5 rounded-xl bg-muted px-4 py-3"], key: line.Id, content: c => c.Markdown(line.Text, style: ["leading-relaxed [&_p]:my-0 [&_p+p]:mt-3"]));
                break;
        }
    }

    // A message of the viewer's own that the others don't see: it is being checked, or it did not pass
    private void RenderWaiting(UIView view, Waiting message)
    {
        view.Column(["gap-0.5"], key: message.Id, content: c =>
        {
            c.Text(["text-sm font-medium", Ink(NameOf(message.UserId))], NameOf(message.UserId));
            c.Text(["leading-relaxed whitespace-pre-wrap break-words opacity-60"], message.Text);

            if (message.Files is { Count: > 0 } files)
            {
                c.Text(["text-sm text-muted-foreground"], string.Join(" · ", files));
            }

            if (message.Held is not { } held)
            {
                c.Text(["text-xs text-muted-foreground"], "Checking");
                return;
            }

            c.Text(["text-xs text-muted-foreground"], held);
            c.Button([Button.OutlineErrorSm, "self-start"], "Remove", onClick: async () =>
            {
                var me = ReactiveScope.UserId;
                _waiting.RemoveAll(w => w.Id == message.Id && w.UserId == me);
            });
        });
    }

    private void RenderComposer(UIView view)
    {
        view.Column(["shrink-0 gap-2 px-3 md:px-4 pt-2 pb-4"], content: c =>
        {
            if (_unanswered.Value)
            {
                c.Text(["px-2 text-sm text-muted-foreground"], "The AI didn't answer. Say it again.");
            }

            foreach (var work in _voice?.Work.Value.Where(w => w.State == LiveWorkState.Running) ?? [])
            {
                c.Row(["items-center justify-between gap-3 px-2"], key: work.Id, content: r =>
                {
                    r.Text(["min-w-0 text-sm text-muted-foreground truncate animate-pulse"], $"{work.Progress ?? "Starting"} · {work.Title}");
                    r.Button([Button.GhostSm], text: "Stop", onClick: async () => StopWork(work.Id));
                });
            }

            c.Text(["sr-only"], _floorWord.Value);
            c.Composer(["relative w-full rounded-3xl bg-card p-2 border border-border"],
                value: _draft.Value,
                placeholder: "Say something",
                maxRows: 6,
                attachments: [.. _pending.Value.Select(p => p.Shown)],
                accept: Accepted,
                maxFileSize: LargestFile,
                onAttachmentAdded: AttachAsync,
                onAttachmentRemoved: async index => _pending.Value = [.. _pending.Value.Where((_, i) => i != index)],
                onAttachmentRefused: async _ => _problem.Value = "That file can't be added. Use an image, a PDF or text, up to 20 MB.",
                onAttachmentError: async args =>
                {
                    // Neither the file's name nor the provider's message is logged: both can hold a person's words
                    Log.Instance.Warning($"Agora room {RoomTag} could not take an attachment");
                    _problem.Value = "The file didn't upload. Try again.";
                },
                onTalk: SendFromComposerAsync,
                onValueChange: async v => _draft.Value = v,
                onSubmit: async text =>
                {
                    _draft.Value = "";
                    await SendFromComposerAsync(text);
                });
        });
    }

    // The thing a person has open: the one they picked, else the one that changed last
    private Document? OpenOne()
    {
        var made = Shown();
        return made.FirstOrDefault(d => d.Id == _open.Value) ?? made.MaxBy(d => d.Changed);
    }

    // Opens a thing for everyone in the room, for the voice's show tool
    private void ShowEveryone(string documentId)
    {
        foreach (var client in _here.Keys)
        {
            _open.SetFor(client, documentId);
        }
    }

    private void RenderMade(UIView view)
    {
        if (OpenOne() is not { } doc)
        {
            view.Column(["flex-1 items-center justify-center p-8"], content: c =>
                c.EmptyState(title: "Nothing made yet", description: "Ask for a page, a game, a painting or a text.", icon: "sparkles"));
            return;
        }

        var made = Shown();
        IReadOnlyList<string> versions = doc.Versions ?? [];
        var shown = _version.Value is { } picked && picked.Document == doc.Id && picked.Version < versions.Count ? picked.Version : versions.Count - 1;

        if (made.Count > 1)
        {
            view.Row(["shrink-0 gap-1 px-3 md:px-4 pt-3 overflow-x-auto"], content: row =>
            {
                foreach (var other in made.OrderByDescending(d => d.Created))
                {
                    row.Button([other.Id == doc.Id ? Button.SecondarySm : Button.GhostSm, "shrink-0"], key: other.Id, text: other.Title, onClick: async () => _open.Value = other.Id);
                }
            });
        }

        view.Row(["shrink-0 items-center justify-between gap-3 px-4 md:px-6 py-3"], content: row =>
        {
            row.Heading(["min-w-0 text-lg font-semibold tracking-tight truncate"], text: doc.Title, level: 2);

            row.Row(["shrink-0 items-center gap-1 max-w-[65%]"], content: r =>
            {
                if (versions.Count > 1)
                {
                    if (shown < versions.Count - 1 && doc.State != DocumentState.Writing)
                    {
                        r.Button([Button.OutlineSm], "Use this", onClick: async () =>
                        {
                            var (done, message) = Restore(doc.Id, shown + 1);
                            _version.Value = done ? null : _version.Value;
                            _problem.Value = done ? null : message;
                        });
                    }

                    for (var i = 0; i < versions.Count; i++)
                    {
                        var index = i;
                        r.Button([index == shown ? Button.SecondarySm : Button.GhostSm], key: $"v{i}", text: $"v{index + 1}", tooltip: doc.Notes is { } notes && index < notes.Count ? notes[index].Note : null,
                            onClick: async () => _version.Value = index == versions.Count - 1 ? null : (doc.Id, index));
                    }
                }

                r.Button([Button.GhostMd], icon: _full.Value ? "minimize-2" : "maximize-2", ariaLabel: _full.Value ? "Back to the conversation" : "Full size", onClick: async () => _full.Value = !_full.Value);
            });
        });

        view.Column(["flex-1 min-h-0 px-3 md:px-6 pb-3 md:pb-6"], content: body => RenderVersion(body, doc, versions, shown));
    }

    private void RenderVersion(UIView view, Document doc, IReadOnlyList<string> versions, int shown)
    {
        string[] frame = ["flex-1 min-h-0 w-full rounded-2xl border border-border"];
        // What is still being written is not checked, so only the person who asked for it watches
        var watches = doc.State == DocumentState.Writing && Watching.SeesUnfinished(doc, ReactiveScope.UserIdOrNull);

        if (doc.Kind is null)
        {
            var text = watches && doc.Markdown.Length > 0 ? doc.Markdown
                : shown >= 0 ? versions[shown]
                : watches ? "Planning"
                : "Being written. It shows here once it is done and checked.";
            view.ScrollArea(rootStyle: ["flex-1 min-h-0 rounded-2xl bg-card border border-border"], content: scroll =>
                scroll.Column(["p-6 md:p-10 max-w-3xl"], content: c => c.Markdown(text)));
        }
        else if (shown < 0)
        {
            if (watches && _drafts.TryGetValue(doc.Id, out var draft))
            {
                view.Preview("", doc.Title, draft: draft, style: frame, key: $"{doc.Id}-draft");
            }
            else
            {
                view.Column([.. frame, "bg-card items-center justify-center gap-3"], content: c =>
                {
                    c.Spinner();
                    c.Text(["text-sm text-muted-foreground"], "Being made. It shows here once it is checked.");
                });
            }
        }
        else if (doc.Kind != MockupKind.Painting)
        {
            view.Preview(versions[shown], doc.Title, three: doc.Kind == MockupKind.Game3D, style: frame, key: $"{doc.Id}-page");
        }
        else if (doc.Pictures is { } pictures && shown < pictures.Count && pictures[shown].Length > 0)
        {
            view.Image(["flex-1 min-h-0 w-full object-contain rounded-2xl"], data: pictures[shown], mimeType: "image/png", alt: doc.Title, key: $"{doc.Id}-p{shown}");
        }
        else
        {
            view.Text(["text-sm text-muted-foreground"], "This version could not be drawn.");
        }
    }
}
