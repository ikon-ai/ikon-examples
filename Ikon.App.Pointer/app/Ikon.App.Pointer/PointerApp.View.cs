public partial class PointerApp
{
    private const string Quiet = "h-11 gap-2 rounded-full bg-white/70 px-4 font-medium text-foreground hover:bg-white";
    private const string Round = "size-11 rounded-full bg-white/70 p-0 text-foreground hover:bg-white";
    private const string Strong = "h-12 gap-2 rounded-full bg-foreground px-6 font-semibold text-white hover:bg-foreground/85";
    private const string Panel = "w-80 rounded-3xl bg-card p-5 text-card-foreground shadow-xl";

    private void Render(UIView view)
    {
        switch (_role.Value)
        {
            case Role.Reader:
                Reader(view);
                break;
            case Role.Owner:
            case Role.Friend:
                Helping(view, isFriend: _role.Value == Role.Friend);
                break;
            default:
                Door(view);
                break;
        }
    }

    private void Helping(UIView view, bool isFriend) =>
        view.Column(["h-dvh w-full overflow-hidden bg-background px-3 text-foreground md:px-8"], key: "helping", content: view =>
        {
            Top(view, isFriend);
            view.Row(["w-full shrink-0 items-center justify-center py-2 md:py-3"], key: "asked", content: view =>
                view.Heading(["min-h-9 text-balance text-center text-2xl font-semibold leading-tight tracking-tight md:min-h-11 md:text-4xl"], level: 1,
                    text: _title.Value.Length > 0 ? _title.Value : isFriend ? "Watching" : "What do you want to do?"));
            view.Stage(["min-h-0 w-full flex-1"], isFriend, _steps.Value > 0, _said.Value, words => AskAsync(words, ReactiveScope.ClientId), key: "stage");

            if (!isFriend)
            {
                view.Column(["mx-auto w-full max-w-2xl shrink-0 gap-2 pb-3 pt-2 md:pb-5"], key: "ask", content: view =>
                {
                    Problem(view);
                    NewGuide(view);
                    view.Composer(["default", "w-full rounded-full border-0 bg-card text-card-foreground shadow-md"], key: "question", placeholder: "Ask how to do something", ariaLabel: "Ask how to do something", sendLabel: "Ask", holdToTalkLabel: "Hold to talk", releaseLabel: "Let go to ask", micBlockedLabel: "Microphone is off", maxRows: 3,
                        value: _draft.Value, onValueChange: async words => _draft.Value = words, onSubmit: AskTypedAsync, onTalk: !_isTalkedOut.Value ? words => AskAsync(words, ReactiveScope.ClientId) : null, talkModel: Ears);
                });
            }
        });

    private async Task AskTypedAsync(string words)
    {
        _draft.Value = "";
        await AskAsync(words, ReactiveScope.ClientId);
    }

    private void Top(UIView view, bool isFriend) =>
        view.Row(["w-full shrink-0 items-center justify-between gap-2 pt-3 md:pt-4"], key: "top", content: view =>
        {
            view.Row(["min-w-0 items-center gap-5"], key: "who", content: view =>
            {
                Name(view);
                view.Text(["truncate text-muted-foreground max-md:hidden"], "Shows you where to press. You do the pressing.");
            });
            view.Row(["items-center gap-2"], content: view =>
            {
                if (!isFriend)
                {
                    Guides(view);
                    Friends(view);
                }

                view.Button([Round], icon: _isQuiet.Value ? "volume-x" : "volume-2", ariaLabel: _isQuiet.Value ? "Turn the voice on" : "Turn the voice off", key: "voice", onClick: async () => SetQuiet(!_isQuiet.Value));
            });
        });

    private static void Name(UIView view) =>
        view.Row(["items-center gap-2"], key: "name", content: view =>
        {
            view.Hand(["size-9 shrink-0"]);
            view.Text(["text-xl font-semibold tracking-tight"], "Pointer");
        });

    private void Guides(UIView view)
    {
        if (_guides.Value.Count == 0)
        {
            return;
        }

        view.Popover(align: Align.End, key: "guides", contentStyle: [Panel],
            trigger: view => view.Button([Round], icon: "book-open", ariaLabel: "Your guides", key: "open"),
            content: view => view.Column(["max-h-80 gap-1 overflow-y-auto"], content: view =>
            {
                foreach (var guide in _guides.Value)
                {
                    view.Link(["block truncate rounded-xl px-3 py-2.5 font-medium text-card-foreground hover:bg-muted"], guide.Title, href: app.JoinUrl(new { guide = guide.Path }), target: "_blank", key: guide.Path);
                }
            }));
    }

    private void Friends(UIView view)
    {
        view.Popover(align: Align.End, key: "friends", contentStyle: [Panel],
            trigger: view => view.Button([Quiet], key: "open", ariaLabel: "Friends", content: view =>
            {
                view.Icon(["size-4"], name: "users");
                view.Text(["ml-2 max-md:hidden"], _inside.Value.Count > 0 ? $"{_inside.Value.Count} watching" : "Invite a friend");
            }),
            content: view => view.Column(["gap-4"], content: view =>
            {
                view.Text(["text-sm text-muted-foreground"], "A friend sees what you share, and can point too. You let them in first.");
                view.CopyField(app.JoinUrl(new { room = app.SessionIdentity.Room }), label: "Link for a friend", clamp: true);

                foreach (var friend in _inside.Value)
                {
                    view.Row(["items-center justify-between gap-2"], key: $"{friend.Client}", content: view =>
                    {
                        view.Text(["min-w-0 truncate font-medium"], friend.Name);
                        view.Button(["h-9 rounded-full bg-muted px-4 text-card-foreground hover:bg-border"], "Remove", ariaLabel: $"Remove {friend.Name}", onClick: () => SendAwayAsync(friend.Client));
                    });
                }
            }));
    }

    private void Problem(UIView view)
    {
        foreach (var visitor in _atTheDoor.Value)
        {
            view.Row(["w-full items-center gap-2 rounded-3xl bg-card py-2 pl-5 pr-2 shadow-md"], key: $"door-{visitor.Client}", content: view =>
            {
                view.Text(["min-w-0 flex-1 font-medium"], $"{visitor.Name} wants to watch and point");
                view.Button(["h-10 rounded-full bg-muted px-4 text-card-foreground hover:bg-border"], "No", ariaLabel: $"Don't let {visitor.Name} in", key: "no", onClick: () => SendAwayAsync(visitor.Client));
                view.Button(["h-10 rounded-full bg-foreground px-5 font-semibold text-white"], "Let in", ariaLabel: $"Let {visitor.Name} in", key: "yes", onClick: () => LetInAsync(visitor.Client));
            });
        }

        if (_problem.Value is { } problem)
        {
            view.Row(["w-full items-center gap-2 rounded-3xl bg-card py-2 pl-5 pr-2 shadow-md"], key: "problem", content: view =>
            {
                view.Text(["min-w-0 flex-1 font-medium"], problem);
                view.Button(["size-10 shrink-0 rounded-full bg-transparent p-0 text-card-foreground hover:bg-muted"], icon: "x", ariaLabel: "Close", key: "close", onClick: async () => _problem.Value = null);
            });
        }
    }

    private void NewGuide(UIView view)
    {
        if (_link.Value is { } link)
        {
            view.Row(["w-full items-end gap-2 rounded-3xl bg-card py-4 pl-5 pr-2 shadow-md"], key: "guide-ready", content: view =>
            {
                view.CopyField(link, style: ["default", "min-w-0 flex-1"], label: "Your guide is ready to send", clamp: true);
                view.Button(["size-10 shrink-0 rounded-full bg-transparent p-0 text-card-foreground hover:bg-muted"], icon: "x", ariaLabel: "Close", key: "close", onClick: async () => _link.Value = null);
            });
        }
    }

    private void Door(UIView view) =>
        view.Column(["h-dvh w-full items-center justify-center gap-6 bg-background px-6 text-center text-foreground"], key: "door", content: view =>
        {
            view.Hand(["size-28"]);

            if (_role.Value == Role.Elsewhere)
            {
                view.Heading(["max-w-md text-balance text-3xl font-semibold"], text: "Pointer is open on another page", level: 1);
                view.Button([Strong], "Use it here", key: "here", onClick: () => TakeOverAsync(ReactiveScope.ClientId));
                return;
            }

            if (_role.Value != Role.AtTheDoor)
            {
                view.Heading(["max-w-md text-balance text-3xl font-semibold"], text: _role.Value == Role.Knocking ? "Waiting to be let in" : "You can't watch this screen", level: 1);
                return;
            }

            view.Heading(["max-w-md text-balance text-3xl font-semibold"], text: "A friend wants you to look at their screen", level: 1);
            view.TextField(["default", "h-12 w-64 rounded-full bg-card px-5 text-center"], bind: _name, placeholder: "Your name", ariaLabel: "Your name", maxLength: LongestName, onSubmit: _ => KnockAsync());
            view.Button([Strong], "Knock", key: "knock", onClick: KnockAsync);
            Problem(view);
        });

    private void Reader(UIView view)
    {
        if (_guide.Value is not { } open)
        {
            view.Column(["h-dvh w-full items-center justify-center gap-6 bg-background px-6 text-center text-foreground"], key: "gone", content: view =>
            {
                view.Hand(["size-28"]);
                view.Heading(["text-3xl font-semibold"], text: "This guide is gone", level: 1);
                view.Link([Strong, "inline-flex items-center"], "Try Pointer", href: app.JoinUrl(null));
            });
            return;
        }

        view.Column(["h-dvh w-full overflow-y-auto bg-background px-4 text-foreground"], key: "guide", content: view =>
            view.Column(["mx-auto w-full max-w-3xl shrink-0 gap-6 py-6 md:gap-8 md:py-10"], content: view =>
            {
                view.Row(["w-full items-center justify-between"], content: view =>
                {
                    Name(view);
                    view.Row(["items-center gap-2"], content: view =>
                    {
                        if (open.IsOwn)
                        {
                            view.Button([_isDeleting.Value ? "h-11 whitespace-nowrap rounded-full bg-[#B3261E] px-5 font-semibold text-white" : Quiet], _isDeleting.Value ? "Delete for good" : "Delete", key: "delete",
                                onClick: () => _isDeleting.Value ? DeleteGuideAsync(open.Path) : AskToDelete());
                        }

                        if (!_isDeleting.Value)
                        {
                            view.Link([Quiet, "inline-flex items-center"], "Try Pointer", href: app.JoinUrl(null), key: "try");
                        }
                    });
                });
                view.Heading(["text-balance text-3xl font-semibold tracking-tight md:text-5xl"], text: open.Guide.Title, level: 1);

                foreach (var (step, i) in open.Guide.Steps.Select((s, i) => (s, i)))
                {
                    view.Column(["w-full gap-4 rounded-3xl bg-card p-4 text-card-foreground shadow-sm md:p-6"], key: $"{i}", content: view =>
                    {
                        view.Row(["items-center gap-4"], content: view =>
                        {
                            view.Text(["w-8 shrink-0 text-center text-3xl font-semibold text-[#D9480F]"], $"{i + 1}");
                            view.Text(["min-w-0 flex-1 text-lg font-medium md:text-xl"], step.Say);
                        });

                        if (open.Pictures[i] is { } picture)
                        {
                            view.Image(["w-full rounded-2xl"], src: picture, alt: step.Say);
                        }
                    });
                }
            }));
    }

    private Task AskToDelete()
    {
        _isDeleting.Value = true;
        return Task.CompletedTask;
    }
}
