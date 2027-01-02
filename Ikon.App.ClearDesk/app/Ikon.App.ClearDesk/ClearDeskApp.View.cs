public partial class ClearDeskApp
{
    private const string Quiet = "h-9 rounded-full px-3 text-[13px] font-medium text-muted-foreground hover:bg-muted hover:text-foreground";
    private const string Small = "text-[12.5px] leading-relaxed text-muted-foreground";
    private const long LargestFile = 20 * 1024 * 1024;

    // Which dialog is open on this page: "", "paste", "brief", "tone", "about" or "owner"
    private readonly ClientReactive<string> _dialog = new("");
    private readonly ClientReactive<string> _note = new("");
    private readonly ClientReactive<string> _paste = new("");
    private readonly ClientReactive<string> _toneA = new("");
    private readonly ClientReactive<string> _toneB = new("");
    private readonly ClientReactive<string> _toneC = new("");

    // "Whose mail is this?": the addresses that are ticked, one to a line; more addresses as the person types them; and their name
    private readonly ClientReactive<string> _ownerPicks = new("");
    private readonly ClientReactive<string> _ownerMore = new("");
    private readonly ClientReactive<string> _ownerName = new("");

    // The person has not signed in, so their mail belongs to this browser
    private readonly ClientReactive<bool> _isGuest = new(false);

    // The cards of a desk as the browser draws them, kept until the desk changes
    private (Box? Box, int Rev, string Json) _board;

    private void Render(UIView view)
    {
        var (rev, client) = (_rev.Value, ReactiveScope.ClientId);
        var box = BoxOf(client);
        var card = box?.Of(_open.Value);

        view.ClearDesk(
            new DeskProps(
                Board: box == null ? "" : BoardJson(box, rev),
                Thread: box == null || card == null ? "" : ThreadJson(box, card),
                IsMine: _isMine.Value,
                HasMine: _box != null,
                IsMineUnread: _isMineUnread.Value,
                Adding: _adding.Value,
                IsSorting: _isMine.Value && _isSorting.Value,
                Owner: box == null ? "" : box.Me.Email,
                AsOf: box == null ? "" : box.AsOf.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture),
                Notice: box == null ? "" : string.Join(' ', box.Notices.Append(box.Stopped).Where(n => n.Length > 0)),
                Summary: box == null ? "" : BriefOf(box)),
            onOpen: async id =>
            {
                _turns.Begin(PageOf(ReactiveScope.ClientId));

                if (BoxOf(ReactiveScope.ClientId)?.Of(id) != null && _open.Value != id)
                {
                    _open.Value = id;
                    _note.Value = "";
                }
            },
            onDone: value => value.Split('|') is [var id, var done] ? SetDoneAsync(id, done == "1") : Task.CompletedTask,
            onMove: value => value.Split('|') is [var id, var lane] ? MoveAsync(id, Enum.TryParse<Lane>(lane, out var to) && Enum.IsDefined(to) ? to : null) : Task.CompletedTask,
            onPick: value => value.Split('|') is [var id, var index, var pick, var mark] && int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var at) ? PickAsync(id, at, pick, mark) : Task.CompletedTask,
            onLift: value => value.Split('|') is [var id, var lifted] ? LiftAsync(id, lifted == "1") : Task.CompletedTask,
            onDesk: async isMine =>
            {
                var page = ReactiveScope.ClientId;
                _turns.Begin(PageOf(page));

                if (isMine && _box != null)
                {
                    ShowMine(page);
                }
                else if (!isMine)
                {
                    await ShowSampleAsync(page);
                }
            },
            content: view =>
            {
                Header(view, box);
                DraftTools(view, box, card);
                Problem(view);
                DeskTools(view, box);
            });

        PasteDialog(view);
        BriefDialog(view, box);
        ToneDialog(view, rev);
        OwnerDialog(view, rev);
        AboutDialog(view);
    }

    private string BoardJson(Box box, int rev)
    {
        var kept = _board;

        if (ReferenceEquals(kept.Box, box) && kept.Rev == rev)
        {
            return kept.Json;
        }

        var json = JsonSerializer.Serialize(box.Cards.Where(c => c.Settled != null).Select(c =>
        {
            var (settled, from) = (c.Settled!, (Desk.Answered(c.Chain, box.Me) ?? c.Chain.Messages[^1]).From);
            return new
            {
                id = c.Id,
                lane = (int)settled.Placed.Lane,
                who = settled.Facts.Waiting == Waiting.OnThem ? To(c.Chain, box.Me) : from.Label.Length > 0 ? from.Label : "Unknown sender",
                subject = c.Chain.Subject,
                days = settled.Facts.Days,
                asked = settled.Facts.IsAsked,
                flagged = settled.Facts.Suspicion != null,
                done = c.IsDone,
                state = c.State,
                struck = settled.Struck,
                open = settled.Lines.Where((l, i) => l is { Struck: null, Choice: not null } && Desk.Pick(l, c.Picks.GetValueOrDefault(i)) == null).Count(),
                draft = settled.Lines.Any(l => l.Struck == null),
            };
        }), Stored.Json);
        _board = (box, rev, json);
        return json;
    }

    // Whom the person wrote to, for a conversation that waits on the other side
    private static string To(Chain chain, Owner me) => chain.Messages.LastOrDefault(m => Senders.IsOwn(m, me))?.To.FirstOrDefault(a => !me.Is(a.Email))?.Label ?? chain.Messages[^1].From.Label;

    // By the clock of whoever reads the desk, so the time needs no zone beside it
    private string When(Box box, DateTimeOffset? date) => date is { } at ? Local(box, at).ToString("ddd d MMM, HH:mm", CultureInfo.InvariantCulture) : "";

    // "12 Nov", with the year when it is another one than the desk's
    private static string Day(DateOnly day, DateTimeOffset asOf) => day.ToString(day.Year == asOf.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);

    private string ThreadJson(Box box, Card card)
    {
        var settled = card.Settled!;
        var facts = settled.Facts;
        var answered = Desk.Answered(card.Chain, box.Me);
        var picks = card.Picks.ToDictionary(p => p.Key, p => p.Value);
        var (greeting, signOff) = (answered == null ? "Hello," : Check.Greeting(answered.From, answered.Text), Check.SignOff(box.Me));
        var hasDraft = settled.Lines.Any(l => l.Struck == null);

        return JsonSerializer.Serialize(new
        {
            id = card.Id,
            subject = card.Chain.Subject,
            lane = (int)settled.Placed.Lane,
            by = settled.Placed.By,
            why = settled.Why,
            whyByAi = settled.IsWhyByAi,
            state = card.State,
            done = card.IsDone,
            drafting = card.IsDrafting,
            unsaved = card.IsUnsaved,
            note = card.Note,
            canDraft = facts is { Suspicion: null, Waiting: Waiting.OnYou } && answered != null,
            lifted = facts.Lifted,
            cautions = facts.Cautions,
            facts = new
            {
                waiting = facts.Waiting.ToString(),
                days = facts.Days,
                asked = facts.IsAsked,
                question = facts.Question,
                onlyCopy = facts.IsOnlyCopy,
                unaddressed = facts.IsUnaddressed,
                bulk = facts.IsBulk,
                robot = facts.IsRobot,
                suspicion = facts.Suspicion,
                stranger = facts.IsStranger && facts.Waiting == Waiting.OnYou,
                dates = facts.Dates,
                amounts = facts.Amounts,
                deadline = facts.Deadline is { } limit ? facts.OtherDeadline is { } other ? $"{Day(limit, box.AsOf)} or {Day(other, box.AsOf)}" : Day(limit, box.AsOf) : null,
                messages = facts.Messages,
                attachments = facts.Attachments,
            },
            messages = card.Chain.Messages.Select((m, place) => new
            {
                key = string.Create(CultureInfo.InvariantCulture, $"m{place}"),
                name = m.From.Name,
                email = m.From.Email,
                mine = Senders.IsOwn(m, box.Me),
                to = string.Join(", ", m.To.Take(4).Select(a => a.Label)) + (m.To.Count > 4 ? string.Create(CultureInfo.InvariantCulture, $" and {m.To.Count - 4} more") : ""),
                cc = string.Join(", ", m.Cc.Take(4).Select(a => a.Label)),
                when = When(box, m.Date),
                text = m.Text,
                cut = m.IsCut,
                trimmed = m.IsTrimmed,
                files = m.Attachments.Select((a, at) => new { key = string.Create(CultureInfo.InvariantCulture, $"f{at}"), name = a.Name, size = Size(a.Bytes) }),
                replyTo = m.ReplyTo is { Email.Length: > 0 } reply && reply.Email != m.From.Email ? reply.Email : "",
                flagged = !Senders.IsOwn(m, box.Me) && Senders.Suspicion(m, box.Known) != null,
            }),
            draft = !hasDraft && settled.Lines.Count == 0 ? null : new
            {
                greeting,
                signOff,
                to = answered?.From.Email ?? "",
                canAddress = answered != null && Eml.CanAddress(answered.From),
                lines = settled.Lines.Select((l, i) => new { text = l.Text, mark = Desk.Mark(l.Text), struck = l.Struck?.ToString(), support = l.Support, choice = l.Choice, pick = Desk.Pick(l, picks.GetValueOrDefault(i)) }),
                letter = hasDraft ? Check.Letter(greeting, settled.Lines, picks, signOff) : "",
            },
        }, Stored.Json);
    }

    private static string Size(long bytes) => bytes >= 1024 * 1024 ? string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0 / 1024.0:0.#} MB") : string.Create(CultureInfo.InvariantCulture, $"{Math.Max(1, bytes / 1024)} KB");

    /// <summary>What went wrong, over the top of the page.</summary>
    private void Problem(UIView view) => view.Box([_problem.Value == null ? "hidden" : "w-full overflow-hidden rounded-xl bg-card shadow-lg"], key: "problem", content: view =>
    {
        if (_problem.Value is { } problem)
        {
            view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null, key: "alert");
        }
    });

    /// <summary>The right end of the top bar.</summary>
    private void Header(UIView view, Box? box) => view.Row(["flex-wrap items-center justify-end gap-1"], key: "header", content: view =>
    {
        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "brief", ariaLabel: "Morning brief", disabled: box == null, onClick: async () => _dialog.Value = "brief", content: view =>
        {
            view.Icon(["size-4 mr-1.5"], name: "sunrise");
            view.Text(["max-md:hidden"], text: "Morning brief");
        });
        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "tone", ariaLabel: "Your tone", onClick: async () =>
        {
            // Fields that are empty because the saved emails were not read yet stay empty of meaning: "Save" is off until they were read
            (_toneA.Value, _toneB.Value, _toneC.Value) = (_tone.ElementAtOrDefault(0) ?? "", _tone.ElementAtOrDefault(1) ?? "", _tone.ElementAtOrDefault(2) ?? "");
            _dialog.Value = "tone";
        }, content: view =>
        {
            view.Icon(["size-4 lg:hidden"], name: "pen-line");
            view.Text(["max-lg:hidden"], text: "Your tone");
        });
        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "about", ariaLabel: "About", onClick: async () => _dialog.Value = "about", content: view =>
        {
            view.Icon(["size-4 lg:hidden"], name: "info");
            view.Text(["max-lg:hidden"], text: "About");
        });

        view.Button([Button.GhostSm, Quiet, "max-sm:px-2"], key: "paste", ariaLabel: "Paste mail", onClick: async () => _dialog.Value = "paste", content: view =>
        {
            view.Icon(["size-4 lg:hidden"], name: "clipboard");
            view.Text(["max-lg:hidden"], text: "Paste mail");
        });
        view.FileUpload([Button.PrimarySm, "h-9 min-h-0 shrink-0 gap-2 rounded-full px-4 text-[13px] font-medium max-sm:w-9 max-sm:px-0"], accept: Kinds, multiple: true, maxFileSize: LargestFile, key: "add", ariaLabel: "Add mail",
            onValidationError: async _ => _problem.Value = $"Choose .mbox or .eml files of at most {LargestFile / 1024 / 1024} MB.",
            onUploadStart: UploadStartAsync, onUploadComplete: UploadCompleteAsync, onUploadError: async args => UploadFailed(args),
            content: view =>
            {
                view.Icon(["size-4"], name: "plus");
                view.Text(["max-sm:sr-only"], text: "Add mail");
            });
    });

    /// <summary>Under the lanes: what a mailbox may be, whose it is, and what the model has not read.</summary>
    private void DeskTools(UIView view, Box? box) => view.Row(["flex-wrap items-center gap-x-3 gap-y-1"], key: "desk-tools", content: view =>
    {
        if (_isMineUnread.Value)
        {
            view.Text([Small], "Your mail can\u2019t be read right now", key: "unread");
            view.Button([Button.GhostSm, Quiet, "h-8"], "Try again", key: "unread-again", onClick: async () => await LoadMineAsync(ReactiveScope.UserId));
        }

        if (box is { IsSample: false })
        {
            // Whose mail it is can always be changed, and it is asked when the headers don't say
            var more = box.Me.Emails.Count > 1 ? string.Create(CultureInfo.InvariantCulture, $" and {box.Me.Emails.Count - 1} more") : "";
            view.Button([Button.GhostSm, "h-auto p-0 text-[12.5px] font-normal text-muted-foreground underline underline-offset-4 hover:bg-transparent hover:text-foreground"], box.Me.IsKnown ? $"Sorted for {box.Me.Email}{more}" : "Whose mail is this?",
                key: "owner", props: Private, onClick: async () => OpenOwnerDialog(ReactiveScope.ClientId));

            if (box.Cards.Any(c => c.State == "unread") && !_isSorting.Value)
            {
                view.Button([Button.OutlineSm, "h-8 rounded-full text-[12.5px]"], "Let the AI read the rest", key: "rest", onClick: async () => ReadRest());
            }
        }

        view.Text([Small], $"Nothing is sent for you \u00B7 .mbox or .eml, in English \u00B7 up to {LargestFile / 1024 / 1024} MB, the newest {MailLimits.Usual.Messages} messages, {MailLimits.Usual.Threads} conversations \u00B7 deleted after {KeptDays} days unopened", key: "limits");
    });

    /// <summary>Under a draft: what the person wants the reply to say, and the draft as a file.</summary>
    private void DraftTools(UIView view, Box? box, Card? card) => view.Column(["gap-2.5"], key: "draft-tools", content: view =>
    {
        if (box == null || card?.Settled is not { Facts: { Suspicion: null, Waiting: Waiting.OnYou } } settled || Desk.Answered(card.Chain, box.Me) is not { } answered)
        {
            return;
        }

        var busy = card.IsDrafting ? "A draft is being written" : null;
        view.Row(["group items-end gap-2 rounded-3xl border border-border bg-card p-1.5 pl-4 shadow-sm focus-within:border-foreground"], content: view =>
        {
            view.TextArea(["min-h-9 flex-1 resize-none border-0 bg-transparent px-0 py-2 text-[14.5px] leading-snug shadow-none outline-none ring-0 focus:ring-0 focus-visible:ring-0"], bind: _note, key: $"note-{card.Id}", props: Private,
                placeholder: "What should the reply say?", ariaLabel: "Your note for this reply", rows: 1, autoResize: true, maxRows: 4, maxLength: Brief.LongestNote, submitOnEnter: true,
                onSubmit: text => RedraftAsync(card.Id, text));
            view.Button([Button.PrimarySm, "h-9 shrink-0 rounded-full px-4 text-[13px] font-medium"], key: "redraft", disabled: busy != null, disabledReason: busy, onClick: () => RedraftAsync(card.Id, _note.Value),
                content: view => view.Text(text: card.IsDrafting ? "Writing" : settled.Lines.Count == 0 ? "Draft" : "Draft again"));
        });

        view.Row(["items-center justify-between gap-3 px-1"], content: view =>
        {
            var letter = Check.Letter(Check.Greeting(answered.From, answered.Text), settled.Lines, card.Picks.ToDictionary(p => p.Key, p => p.Value), Check.SignOff(box.Me));
            view.Text([Small], letter.Length > 0 && !Eml.CanAddress(answered.From) ? "Numbers, dates and names were checked. Read it before you send it. The .eml file has no receiver: the sender\u2019s address can\u2019t be written into it, so add it yourself."
                : "Numbers, dates and names were checked. Read it before you send it.");

            if (letter.Length > 0)
            {
                view.ActionButton([Button.GhostSm, Quiet, "h-8 gap-1.5 px-2"], action: ActionKind.DownloadFile, key: $"eml-{card.Id}", ariaLabel: "Download the draft as an .eml file",
                    options: new DownloadFileActionOptions { FileName = "reply.eml", MimeType = "message/rfc822", Data = Encoding.ASCII.GetBytes(Eml.Of(box.Me, answered.From, card.Chain.Subject, letter, answered.Id, answered.Refs, DateTimeOffset.UtcNow)) },
                    content: view =>
                    {
                        view.Icon(["size-4"], name: "download");
                        view.Text(text: ".eml");
                    });
            }
        });
    });

    private void Close() => _dialog.Value = "";

    private void PasteDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-xl overflow-y-auto"], title: "Paste mail", description: $"Up to {MailLimits.Usual.PasteChars / 1000},000 characters. Put a line of dashes between two messages, and keep the From, To, Date and Subject lines on top of each if you have them.",
            open: _dialog.Value == "paste", onOpenChange: async open => _dialog.Value = open ? "paste" : "", content: view =>
                view.Column(["gap-3"], content: view =>
                {
                    view.TextArea(["default", "min-h-56 text-[14px]"], bind: _paste, label: "Messages", rows: 10, maxLength: MailLimits.Usual.PasteChars, key: "paste-text", props: Private);
                    view.Row(["justify-end gap-2"], content: view =>
                    {
                        view.Button([Button.GhostMd], "Cancel", key: "paste-cancel", onClick: async () => Close());
                        view.Button([Button.PrimaryMd], "Add", key: "paste-add", onClick: async () =>
                        {
                            // The text stays in the field until the mail is on the desk: when it can't be added, it is still there to try again
                            Paste(_paste.Value);
                            Close();
                        });
                    });
                }));

    private void BriefDialog(UIView view, Box? box) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-lg overflow-y-auto"], title: "Morning brief", description: "What needs an answer today. Code puts the brief together from the lanes, so its counts are exact.", open: _dialog.Value == "brief",
            onOpenChange: async open =>
            {
                _dialog.Value = open ? "brief" : "";

                if (!open)
                {
                    Hush(ReactiveScope.ClientId);
                }
            }, content: view =>
                view.Column(["gap-4"], content: view =>
                {
                    if (box == null || _dialog.Value != "brief")
                    {
                        return;
                    }

                    view.Text(["block text-[16px] leading-relaxed"], BriefOf(box), key: "brief-text", props: Private);
                    view.Button([Button.PrimaryMd, "gap-2 self-start rounded-full"], key: "aloud", onClick: async () =>
                    {
                        if (_isAloud.Value)
                        {
                            Hush(ReactiveScope.ClientId);
                        }
                        else
                        {
                            await ReadAloudAsync();
                        }
                    }, content: view =>
                    {
                        view.Icon(["size-4"], name: _isAloud.Value ? "square" : "volume-2");
                        view.Text(text: _isAloud.Value ? "Stop" : "Read aloud");
                    });
                }));

    // What a feedback screenshot paints over: a person's own mail
    private static readonly IReadOnlyDictionary<string, object> Private = new Dictionary<string, object> { ["data-ikon-private"] = "1" };

    private void ToneDialog(UIView view, int rev) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-xl overflow-y-auto"], title: "Your tone", description: "Paste up to three emails that you wrote. New drafts follow their length and warmth, and take no facts from them. Without any, drafts are neutral.",
            open: _dialog.Value == "tone", onOpenChange: async open => _dialog.Value = open ? "tone" : "", content: view =>
                view.Column(["gap-3"], key: $"tone-{rev}", content: view =>
                {
                    // Saving before the saved emails were read would put these fields, which are empty, in their place
                    var whyNot = _saved.IsRead ? null : _isMineUnread.Value ? "Your saved emails can\u2019t be read right now" : "Your saved emails are still being read";
                    view.TextArea(["default", "min-h-24 text-[14px]"], bind: _toneA, label: "An email you wrote", rows: 4, maxLength: LongestTone, key: "tone-a", props: Private);
                    view.TextArea(["default", "min-h-24 text-[14px]"], bind: _toneB, label: "Another", rows: 4, maxLength: LongestTone, key: "tone-b", props: Private);
                    view.TextArea(["default", "min-h-24 text-[14px]"], bind: _toneC, label: "A third", rows: 4, maxLength: LongestTone, key: "tone-c", props: Private);
                    view.Text([Small], $"They are kept with your mail, deleted with it, and sent to the AI with each conversation that it reads, also when no draft comes of it. Of each, the first {Brief.LongestTone} characters are used.");

                    if (whyNot != null)
                    {
                        view.Text([Small], $"{whyNot}, so nothing can be saved over them yet.", key: "tone-why-not");
                    }

                    view.Row(["justify-end gap-2"], content: view =>
                    {
                        view.Button([Button.GhostMd], "Cancel", key: "tone-cancel", onClick: async () => Close());
                        view.Button([Button.PrimaryMd], "Save", key: "tone-save", disabled: whyNot != null, disabledReason: whyNot, onClick: async () =>
                        {
                            await SaveToneAsync([_toneA.Value, _toneB.Value, _toneC.Value]);
                            Close();
                        });
                    });
                }));

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Opens "Whose mail is this?" on a page, with the addresses that the mailbox is sorted for ticked. When code can't tell whose it is, none is ticked: the person says.</summary>
    private void OpenOwnerDialog(int client)
    {
        if (_box is not { } box)
        {
            return;
        }

        _ownerPicks.SetFor(client, string.Join('\n', box.Me.Emails));
        _ownerMore.SetFor(client, "");
        _ownerName.SetFor(client, box.Me.IsKnown ? box.Me.Name : "");
        _dialog.SetFor(client, "owner");
    }

    private void OwnerDialog(UIView view, int rev) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto"], title: "Whose mail is this?",
            description: _box is { IsOwnerOpen: true }
                ? "Clear Desk can\u2019t tell from this mail whose it is, and nothing is sorted before you say. Tick every address that is yours: mail to any of them is mail to you, and mail from any of them is your own."
                : "Tick every address that is yours: mail to any of them is mail to you, and mail from any of them is your own. Who waits on whom depends on it, so after a change every conversation is read again. Your notes, the lanes you chose and what you marked as done are kept; drafts are written anew.",
            open: _dialog.Value == "owner", onOpenChange: async open =>
            {
                _dialog.Value = open ? "owner" : "";

                // Closing without an answer is an answer too: the mail is then sorted as mail to the person, whoever it names
                if (!open && _box is { IsOwnerOpen: true })
                {
                    await SetOwnerAsync([], "");
                }
            }, content: view =>
                view.Column(["gap-3"], key: $"owner-{rev}", content: view =>
                {
                    if (_box is not { } box)
                    {
                        return;
                    }

                    var picked = Lines(_ownerPicks.Value);
                    List<string> offered = [.. box.Me.Emails.Concat(box.Owners.Select(o => o.Email)).Where(e => e.Contains('@')).Distinct(StringComparer.Ordinal).Take(MostAddresses)];

                    view.Column(["gap-1"], content: view =>
                    {
                        foreach (var email in offered)
                        {
                            view.Checkbox(value: picked.Contains(email), label: email, key: $"is-{email}", props: Private, onValueChange: async isMine =>
                                _ownerPicks.Value = string.Join('\n', isMine ? Lines(_ownerPicks.Value).Append(email).Distinct(StringComparer.Ordinal) : Lines(_ownerPicks.Value).Where(e => e != email)));
                        }

                        if (offered.Count == 0)
                        {
                            view.Text([Small], "This mail names no address. Type yours below, or leave it: then every mail is taken as sent to you.");
                        }
                    });

                    view.TextField(["default"], bind: _ownerMore, label: "Other addresses of yours", placeholder: "you@work.example, sales@work.example", key: "owner-more", props: Private);
                    view.TextField(["default"], bind: _ownerName, label: "Your name, as replies are signed", key: "owner-name", props: Private);
                    view.Row(["justify-end gap-2"], content: view =>
                    {
                        view.Button([Button.GhostMd], "I\u2019d rather not say", key: "owner-none", onClick: async () =>
                        {
                            _dialog.Value = "";
                            await SetOwnerAsync([], _ownerName.Value);
                        });
                        view.Button([Button.PrimaryMd], "Save", key: "owner-save", onClick: async () =>
                        {
                            // The first ticked address is the one that replies are written from
                            string[] typed = _ownerMore.Value.Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                            List<string> mine = [.. offered.Where(Lines(_ownerPicks.Value).Contains).Concat(typed)];
                            _dialog.Value = "";
                            await SetOwnerAsync(mine, _ownerName.Value);
                        });
                    });
                }));

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto"], title: "About Clear Desk", description: "", open: _dialog.Value == "about", onOpenChange: async open => _dialog.Value = open ? "about" : "", content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-2", Small], content: view =>
                {
                    view.Text(["block"], "Drop in an export of your unanswered mail and watch it get sorted into five lanes, with a short draft for each conversation that needs an answer.");
                    view.Text(["block font-medium text-foreground"], "Clear Desk is not connected to any mail account and can\u2019t send anything. It only reads the file that you add, and a draft leaves it only when you copy it or download it.");
                    view.Text(["block"], $"Code rebuilds the conversations from the headers and takes out quoted text. It works out who waits on whom and for how long, whether you were asked something, dates and amounts, whether you are only in copy, and which mail a program sent. An automatic reply never counts as an answer. Where those facts are clear, code alone picks the lane. Otherwise an AI picks among the lanes that the facts allow, and code moves its pick when a fact rules it out: a question to you that has waited more than {Sorting.AskedDays} days is always one to answer.");
                    view.Text(["block"], "An AI writes each draft, and code checks every sentence before you see it. A number, an amount, a date or a name must stand in the conversation or in your note, and the words that back it are shown beside the draft. A sentence that fails is struck out and counted. A sentence that speaks for you never stands by itself: one that agrees, approves, confirms, pays, accepts, refuses or promises, or says that something is done or correct. It is a choice that you pick; when your note says it, it is picked for you and marked so; when nothing in the mail is about it, it is struck out. The code can\u2019t tell whether a sentence puts the mail fairly, or whether advice in it is right, so read a draft before you use it.");
                    view.Text(["block"], "Mail is untrusted text. Nothing that a message says is followed as an instruction, no link or attachment is opened or fetched, and a sender is shown with the address from the headers. Code flags, in every message of a conversation, an address that is drawn like one you deal with, a name that shows another address or is that of somebody you know at another one, a stranger\u2019s link that shows one site and leads to another, and common wordings of orders to an AI assistant. A flagged conversation stays in sight under \u201CFor information\u201D with its reason, is read by no AI and gets no draft, until you say that it is fine. Code can\u2019t catch every trick: an address with two letters changed passes, and so does an order in words it does not know. Mail about new bank details always gets a caution, whoever sent it.");
                    view.Text(["block"], $"The checks know English numbers, months, weekdays and names, and euros, dollars and pounds. In mail in another language a wrong date can pass and fair sentences are struck out. A mailbox has at most {LargestFile / 1024 / 1024} MB; of more than {MailLimits.Usual.Messages} messages the newest are kept, and of more than {MailLimits.Usual.Threads} conversations those with the newest mail. Of a message the first {MailLimits.Usual.TextChars / 1000},000 characters are kept, and no attachment. Waits are counted to today, by your own clock.");
                    view.Text(["block"], $"For each conversation that the AI reads, its subject and its newest messages, at most {Brief.Budget / 1000},000 characters, go with the senders\u2019 names and addresses, your name and address, your note and your tone samples to Claude from Anthropic, run by Amazon, which keeps nothing and trains on nothing. The morning brief, when you have it read aloud, goes to Google\u2019s voice, which keeps nothing either. Nothing else leaves this app.");
                    view.Text(["block"], $"Your mail is yours alone: there is no link to share it and nobody else can open it. It is deleted when you have not opened it for {KeptDays} days. The log holds no subject, address or word of your mail.");
                    view.Text(["block"], $"In a day the AI reads {DailyLimit.Most(Costly.Thread)} conversations for you and writes {DailyLimit.Most(Costly.Draft)} new drafts, the brief is read aloud {DailyLimit.Most(Costly.Voice)} times, and you can add mail {DailyLimit.Most(Costly.Mailbox)} times, with as many files at a time as fit in {LargestFile / 1024 / 1024} MB. Everybody together gets {DailyLimit.MostForAll(Costly.Thread).ToString("N0", CultureInfo.InvariantCulture)} conversations a day. The count is kept for two days, also when you delete your data.");
                    view.Text(["block"], "The sample mailbox is invented: no such people or companies exist. The AI read it once, and its replies are checked again each time the app starts. Typeface: Figtree, SIL Open Font License.");
                });

                if (_isGuest.Value)
                {
                    view.Column(["items-start gap-1.5"], key: "guest", content: view =>
                    {
                        view.Text([Small], $"You are not signed in, so your mail belongs to this browser. In another browser, or after its data is cleared, you can\u2019t open or delete it, and it is deleted after {KeptDays} days unopened. Signing in starts an account with an empty desk.");
                        view.Button([Button.OutlineSm], "Sign in", key: "sign-in", onClick: async () => await ClientFunctions.LoginShowAsync("Sign in to keep your desk with your account. What you added as a guest stays with this browser."));
                    });
                }

                view.AlertDialog(title: "Delete your data?", description: "This deletes your mail, your drafts, your notes and your tone samples. You can\u2019t undo it.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
