public partial class HelloUpThereApp
{
    private const string AppName = "Hello Up There";

    // The same colours as GOD_COLORS in colors.ts, a little deeper so that they show on a light card
    private static readonly string[] Colors = ["#F0A21E", "#17A398", "#E85D8A", "#8B5CF6", "#7DB928", "#3B6FE0", "#F26B4E", "#3CC48D"];

    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            if (_shown.Value is not { } shown || !_whereIs.TryGetValue(ReactiveScope.ClientId, out var live))
            {
                return;
            }

            view.Sky(live.Read(SkyNodes.LandOf), shown.Me, shown.Listener, shown.Chosen?.Id ?? 0, _sheet.Value != Sheet.None, async id => Choose(int.TryParse(id, out var who) ? who : 0));
            Top(view, shown);

            if (shown.Chosen is { } card)
            {
                PersonCard(view, card);
            }

            Talkbar(view, shown);

            if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-24 mx-auto max-w-sm"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Warning, onDismiss: async () => _problem.Value = null));
            }

            StoryDialog(view, live);
            InviteDialog(view, live);
            NameDialog(view, shown);
            AboutDialog(view);
            ForgetDialog(view);
        });
    }

    private void Choose(int who)
    {
        Here.Choose(ReactiveScope.ClientId, who);
        Show(Here);
    }

    private void Top(UIView view, Shown shown)
    {
        view.Row(["absolute inset-x-0 top-0 items-start justify-between gap-3 p-4 md:p-6 pointer-events-none"], key: "top", content: view =>
        {
            view.Column(["items-start gap-2"], content: view =>
            {
                view.Heading(["text-2xl md:text-4xl font-bold leading-none tracking-tight text-white drop-shadow-[0_1px_10px_rgba(44,27,61,0.55)]"], text: AppName, level: 1);
                view.Row(["items-center gap-1 pointer-events-auto"], content: view =>
                {
                    view.Button([Button.SecondarySm, "h-9 rounded-full"], $"Day {shown.Days}", icon: "book-open", ariaLabel: $"Day {shown.Days}. What happened here", onClick: async () => _sheet.Value = Sheet.Story);
                    view.Button([Button.GhostMd, "size-10 rounded-full p-0 text-white hover:bg-white/20"], icon: "info", ariaLabel: $"About {AppName}", onClick: async () => _sheet.Value = Sheet.About);
                });
            });

            view.Column(["items-end gap-2 pointer-events-auto"], content: view =>
            {
                view.Button([Button.SecondaryMd, "rounded-full whitespace-nowrap max-md:h-10 max-md:px-3"], "Invite a friend", icon: "user-plus", onClick: InviteAsync);

                foreach (var god in shown.Gods.OrderByDescending(g => g.IsMe).Take(6))
                {
                    GodChip(view, god);
                }
            });
        });
    }

    private void GodChip(UIView view, ShownGod god)
    {
        var liked = god.Friends == 0 ? "" : $"{god.Friends} {(god.Friends == 1 ? "likes" : "like")} {(god.IsMe ? "you" : "them")}";

        void Inside(UIView view) => view.Row(["items-center gap-2"], content: view =>
        {
            Dot(view, god.Color);
            view.Text(["text-sm font-semibold"], god.IsMe ? $"You are {god.Name}" : god.Name);

            if (liked.Length > 0)
            {
                view.Text(["text-sm text-muted-foreground max-md:hidden"], liked);
            }

            if (god.IsMe)
            {
                view.Icon(["size-3.5 opacity-60"], name: "pencil");
            }
        });

        if (god.IsMe)
        {
            view.Button([Button.SecondarySm, "h-9 rounded-full"], key: "god-me", ariaLabel: $"Your name down there: {god.Name}", onClick: async () => _sheet.Value = Sheet.Name, content: Inside);
            return;
        }

        view.Row(["h-9 items-center rounded-full bg-card/90 px-3"], key: $"god-{god.Color}-{god.Name}", content: Inside);
    }

    private static void Dot(UIView view, int color) => view.Box([$"size-3 shrink-0 rounded-full bg-[{Colors[Math.Max(0, color) % Colors.Length]}]"]);

    private void PersonCard(UIView view, Card card)
    {
        view.Column(["absolute left-3 right-3 bottom-40 md:left-6 md:right-auto md:bottom-6 md:w-80 gap-3 rounded-3xl bg-card/95 p-4 shadow-xl"], key: $"card-{card.Id}", content: view =>
        {
            view.Row(["items-start justify-between gap-2"], content: view =>
            {
                view.Column(["gap-0.5"], content: view =>
                {
                    view.Heading(["text-xl font-bold leading-tight"], text: card.Name, level: 2);
                    view.Text(["text-sm text-muted-foreground"], card.Short);
                });
                view.Button([Button.GhostSm, "size-9 rounded-full p-0"], icon: "x", ariaLabel: "Close", onClick: async () => Choose(0));
            });
            view.Text(["text-sm font-semibold"], card.Now);
            Fact(view, "About you", [card.AboutMe]);

            foreach (var other in card.AboutOthers)
            {
                view.Row(["items-center gap-2 -mt-1"], key: $"other-{other.Name}", content: view =>
                {
                    Dot(view, other.Color);
                    view.Text(["min-w-0 text-sm"], $"{other.Name}: {char.ToLowerInvariant(other.Thinks[0])}{other.Thinks[1..]}");
                });
            }

            if (card.Remembers.Count > 0)
            {
                Fact(view, "Remembers", card.Remembers);
            }

            if (card.Feels.Count > 0)
            {
                Fact(view, "Others", card.Feels, "max-md:hidden");
            }
        });
    }

    private static void Fact(UIView view, string title, IReadOnlyList<string> facts, string style = "") =>
        view.Column(["gap-0.5", style], key: title, content: view =>
        {
            view.Text(["text-xs font-semibold text-muted-foreground"], title);

            for (var i = 0; i < facts.Count; i++)
            {
                // A phone has room for the first two
                view.Text(["block text-sm leading-snug", i > 1 ? "max-md:hidden" : ""], facts[i], key: $"{title}-{i}");
            }
        });

    private void Talkbar(UIView view, Shown shown)
    {
        var name = shown.Listener > 0 ? Cast.Of(shown.Listener).Name : "them";
        view.Box(["absolute inset-x-3 bottom-3 md:bottom-6 mx-auto max-w-md"], key: "talk", content: view =>
            view.Composer(["default", "rounded-3xl border-0 bg-card shadow-xl"], key: "say", placeholder: shown.IsThinking ? $"{name} is thinking" : shown.IsAsked ? $"Answer {name}" : $"Say something to {name}", ariaLabel: $"Say something to {name}", maxRows: 3, spaceToTalk: false,
                talkHint: string.Join(", ", Cast.All.Select(c => c.Name)), onSubmit: TellAsync, onTalk: TellAsync));
    }

    private void StoryDialog(UIView view, LiveWorld live) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-lg"], title: "What happened here", description: "Everything in this list really happened.", open: _sheet.Value == Sheet.Story, onOpenChange: async open => _sheet.Value = open ? Sheet.Story : Sheet.None, content: view =>
        {
            var (beliefs, story) = live.Read(w => (w.Beliefs.AsEnumerable().Reverse().ToList(), w.Story.Where(h => h.Weight >= 2).Reverse().Take(14).ToList()));
            view.ScrollArea(rootStyle: ["max-h-[60dvh]"], content: view => view.Column(["gap-5 pr-3"], content: view =>
            {
                foreach (var belief in beliefs)
                {
                    view.Column(["gap-0.5"], key: $"belief-{belief.Day}-{belief.Name}", content: view =>
                    {
                        view.Text(["block text-lg font-bold leading-tight"], Life.Capital(belief.Name));
                        view.Text(["block text-sm"], $"\u201c{belief.Saying}\u201d says {Cast.Of(belief.By).Name}");
                        view.Text(["block text-sm text-muted-foreground"], $"Day {belief.Day}. {belief.Because}");
                    });
                }

                view.Column(["gap-3"], key: "story", content: view =>
                {
                    if (story.Count == 0)
                    {
                        view.EmptyState(title: "Nothing yet", description: "Do something they will talk about.", icon: "cloud-rain");
                    }

                    foreach (var day in story.GroupBy(h => h.Day))
                    {
                        view.Column(["gap-1"], key: $"day-{day.Key}", content: view =>
                        {
                            view.Text(["block text-sm font-bold"], $"Day {day.Key}");

                            foreach (var (happening, i) in day.Select((h, i) => (h, i)))
                            {
                                view.Text(["block text-sm leading-snug"], happening.Text, key: $"story-{i}");
                            }
                        });
                    }
                });
            }));
        });

    private void InviteDialog(UIView view, LiveWorld live) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-md"], title: "Invite a friend", description: "Your friend sees this world from the sky too, and has a light of their own colour. People will compare the two of you.", open: _sheet.Value == Sheet.Invite, onOpenChange: async open => _sheet.Value = open ? Sheet.Invite : Sheet.None, content: view =>
        {
            var link = app.JoinUrl(new { world = live.Id });
            view.Column(["items-center gap-4"], content: view =>
            {
                view.Box(["rounded-2xl bg-white p-3"], content: view => view.QR(["size-48"], value: link, size: 192, alt: "Open this world on a phone"));
                view.CopyField(link, label: "Link to this world", style: ["default", "w-full"]);

                if (IsOwner(live))
                {
                    view.Button([Button.OutlineSm, "rounded-full"], "Stop sharing", key: "unshare", onClick: StopSharingAsync);
                }
                else
                {
                    view.Button([Button.OutlineSm, "rounded-full"], "Leave and be forgotten here", key: "leave", onClick: LeaveForGoodAsync);
                }
            });
        });

    private void NameDialog(UIView view, Shown shown) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-sm"], title: "What should people call you?", description: "Until you choose a name, people call you by the colour of your light.", open: _sheet.Value == Sheet.Name, onOpenChange: async open => _sheet.Value = open ? Sheet.Name : Sheet.None, content: view =>
            view.Column(["gap-3"], content: view =>
            {
                view.TextField(["default"], bind: _nameDraft, ariaLabel: "Your name", placeholder: Names.Colors[Math.Max(0, shown.Me)], maxLength: 16, onSubmit: async _ => await RenameAsync(), clearOnSubmit: false, invalid: _nameProblem.Value != null);

                if (_nameProblem.Value is { } problem)
                {
                    view.Text(["text-sm font-semibold text-error-primary"], problem);
                }

                view.Button([Button.PrimaryMd], "Save", onClick: RenameAsync);
            }));

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-md"], title: AppName, description: "A small world whose people talk to you, and remember what you did.", open: _sheet.Value == Sheet.About, onOpenChange: async open => _sheet.Value = open ? Sheet.About : Sheet.None, content: view =>
            view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(["block"], "An AI writes what people say and chooses what they do about your words, and the AI services it uses don't train on them. The weather, the food, the friendships and everything else follow fixed rules.");
                view.Text(["block"], "The world is kept for you, with your name in it and what you said to people. It goes on a little while you are away. Everybody who has the link to a shared world sees the same world. After 90 days without a visit it is deleted.");
                view.Button([Button.OutlineErrorSm, "w-fit rounded-full"], "Delete my data", onClick: async () => _sheet.Value = Sheet.Forget);
                view.Text(["block text-muted-foreground"], "Drawn with three.js, MIT License. Lettering: Gabarito by Naipe Foundry, SIL Open Font License. The voices are made by an AI.");
            }));

    private void ForgetDialog(UIView view) =>
        view.AlertDialog(open: _sheet.Value == Sheet.Forget, onOpenChange: async open => _sheet.Value = open ? Sheet.Forget : Sheet.None, title: "Delete your data?", description: "Your world and your name are deleted, and the people in the worlds of friends forget you. This can't be undone.",
            cancelLabel: "Keep it", actionLabel: "Delete", actionStyle: [Button.ErrorMd], onAction: ForgetMeAsync);
}
