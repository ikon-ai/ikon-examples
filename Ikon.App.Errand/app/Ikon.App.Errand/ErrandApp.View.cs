/// <summary>The page: the town, what the runners brought, and the bar to talk to them.</summary>
public partial class ErrandApp
{
    private enum Menu
    {
        None,
        Mine,
        Friends,
        Share,
        Delete,
        DeleteAll,
    }

    private static readonly string[] Hares = ["Pip", "Moss", "Fig", "Dot"];
    private static readonly string[] Scarves = ["#E4472F", "#2F5BD0", "#F2A71B", "#8B3F8F"];
    private static readonly string[] Ideas = ["A weekend cottage by a lake, two hours from Tampere, for six and a dog, under 400 euros", "Who repairs old record players in Helsinki?", "A quiet hotel in Lisbon with a pool, under 150 euros a night"];

    private const string RoundButton = "size-11 shrink-0 rounded-full bg-white text-foreground shadow-md";
    private const string ComeIn = "motion-[0:opacity-0_translate-y-3,100:opacity-100_translate-y-0] motion-duration-300ms motion-reduce:motion-none";

    private readonly ClientReactive<Menu> _menu = new(Menu.None);
    private readonly ClientReactive<bool> _isWriting = new(false);
    private readonly ClientReactive<int> _again = new(0);
    private readonly ClientReactive<bool> _isQuiet = new(false);
    private readonly ClientReactive<int> _page = new(0);
    private readonly ClientReactive<Opened?> _opened = new(null);
    private readonly ClientReactive<string?> _link = new(null);

    /// <summary>The fact that somebody pressed.</summary>
    /// <param name="Condition">The condition whose sign was pressed, or null.</param>
    private sealed record Opened(int Option, int Fact, string? Condition);

    private void Render(UIView view)
    {
        if (view.IsSnapshot)
        {
            // Drawn before the page connects, and the same for everybody: only the sample may be in it
            view.SnapshotReveal(view => Page(view, Sample.Value));
            return;
        }

        Page(view, Shown);
    }

    private void Page(UIView view, Errand errand)
    {

        view.Column(["h-dvh w-full overflow-hidden bg-background text-foreground md:flex-row"], content: view =>
        {
            view.Column(["relative min-h-0 flex-1 md:h-full"], key: "map", content: view =>
            {
                view.Town(errand, Hares, _again.Value, _page.Value, _isQuiet.Value, OpenPageAsync);
                TopBar(view);

                view.Box(["absolute inset-x-0 bottom-0 z-20 hidden justify-center p-6 md:flex"], key: "wide-bar", content: view =>
                    view.Box(["w-full max-w-xl"], content: view => TalkBar(view)));
            });

            view.Column(["min-h-0 basis-[54%] gap-0 rounded-t-3xl bg-card shadow-2xl md:m-4 md:ml-0 md:w-[27rem] md:shrink-0 md:basis-auto md:rounded-3xl md:shadow-xl"], key: "sheet", content: view =>
            {
                view.ScrollArea(rootStyle: ["min-h-0 flex-1"], key: "found", content: view =>
                    view.Column(["gap-5 p-5 md:p-6"], content: view => Sheet(view, errand)));
                view.Box(["shrink-0 p-3 pt-1 md:hidden"], key: "narrow-bar", content: view => TalkBar(view));
            });

            FactDialog(view, errand);
            PageDialog(view, errand);
            Dialogs(view);
        });
    }

    // The files of an errand may have gone since the page read the list
    private IEnumerable<Mine> Kept => _mine.Value.Where(m => Shelf.KeptUntil(DateTimeOffset.FromUnixTimeMilliseconds(m.SentAt)) > DateTimeOffset.UtcNow);

    private void TopBar(UIView view) =>
        view.Row(["absolute inset-x-0 top-0 z-20 items-start justify-between gap-3 p-3 md:p-6 pointer-events-none"], key: "top", content: view =>
        {
            if (IsVisiting)
            {
                view.Heading(["max-w-[15rem] text-2xl leading-[1.05] font-extrabold tracking-tight text-balance md:max-w-md md:text-5xl md:leading-none"], text: "Say what you need. Watch it get found.", level: 1);
            }
            else
            {
                view.Text(["text-2xl leading-none font-extrabold tracking-tight md:text-3xl"], key: "name", text: "Errand");
            }

            view.Row(["shrink-0 gap-2 pointer-events-auto"], key: "actions", content: view =>
            {
                if (!IsVisiting)
                {
                    view.Button([Button.GhostMd, Button.Icon, RoundButton], key: "new", icon: "plus", ariaLabel: "New errand", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId()[..10] })));
                    view.Button([Button.GhostMd, Button.Icon, RoundButton], key: "friends", icon: "user-plus", ariaLabel: "Friends", onClick: async () => _menu.Value = Menu.Friends);
                }

                if (!view.IsSnapshot && Kept.Any())
                {
                    view.Button([Button.GhostMd, Button.Icon, RoundButton], key: "mine", icon: "list", ariaLabel: "Your errands", onClick: async () =>
                    {
                        // A room may have changed hands, or an errand been deleted on another page, since this page opened
                        FetchMine(ReactiveScope.ClientId, ReactiveScope.UserId);
                        _menu.Value = Menu.Mine;
                    });
                }

                view.Button([Button.GhostMd, Button.Icon, RoundButton], key: "sound", icon: _isQuiet.Value ? "volume-x" : "volume-2", ariaLabel: _isQuiet.Value ? "Sound on" : "Sound off", onClick: async () => _isQuiet.Value = !_isQuiet.Value);
            });
        });

    // ---------- talking to the runners ----------

    private void TalkBar(UIView view)
    {
        var errand = IsVisiting ? null : _errand.Value;
        var isOut = errand?.Stage is Stage.Running or Stage.Paused;

        view.Column(["gap-2"], content: view =>
        {
            if (_problem.Value is { } problem)
            {
                view.Alert(problem, tone: SemanticTone.Error, key: "problem", onDismiss: async () => _problem.Value = null);
            }

            if (_elsewhere.Value is { } there)
            {
                view.Row(["items-center justify-between gap-3 rounded-2xl bg-white p-3 pl-4 shadow-lg"], key: "elsewhere", content: view =>
                {
                    view.Text(["text-base font-semibold"], "Your errand is on its way.");
                    view.Link([Button.PrimarySm, "rounded-full"], text: "Go to it", href: there, rel: "external");
                });
            }

            if (Welcome.IsAway)
            {
                view.Row(["items-center justify-between gap-3 rounded-2xl bg-white p-3 pl-4 shadow-lg"], key: "away", content: view =>
                {
                    view.Text(["text-base font-semibold"], Arrival.Unreachable);
                    view.Button([Button.PrimarySm], "Try again", onClick: async () => FetchAgain());
                });
            }

            if (_trouble.Value is { } trouble)
            {
                view.Row(["items-center justify-between gap-3 rounded-2xl bg-white p-3 pl-4 shadow-lg"], key: "trouble", content: view =>
                {
                    view.Text(["text-base font-semibold"], trouble);
                    view.Button([Button.PrimarySm], "Try again", onClick: TryAgainAsync);
                });
            }

            if (isOut)
            {
                view.Row(["justify-center gap-2"], key: "reins", content: view =>
                {
                    var isPaused = errand!.Stage == Stage.Paused;
                    view.Button([Button.GhostSm, "rounded-full bg-white shadow-md"], isPaused ? "Go on" : "Pause", key: "pause", icon: isPaused ? "play" : "pause", onClick: async () =>
                    {
                        if (isPaused)
                        {
                            Out.Resume();
                            GoOn();
                        }
                        else
                        {
                            Out.Pause();
                        }
                    });
                    view.Button([Button.GhostSm, "rounded-full bg-white shadow-md"], "Call the hares home", key: "stop", icon: "house", onClick: async () => Out.Stop());
                });
            }

            if (IsVisiting && !_isWriting.Value)
            {
                view.Button([Button.PrimaryLg, "mx-auto rounded-full px-7 text-lg font-bold shadow-xl max-md:w-full"], "Send them on your errand", key: "yours", onClick: async () => _isWriting.Value = true);
                return;
            }

            // Without the bar nothing more is written down or checked for somebody who has used up the day
            if (WhyNotSay is { } used)
            {
                view.Text(["block rounded-2xl bg-white p-3 px-4 text-base font-semibold shadow-lg max-md:bg-muted max-md:shadow-none"], key: "used", text: used);
                return;
            }

            if (IsVisiting && _draft.Value.Length == 0)
            {
                view.Column(["items-center gap-1.5 max-md:items-stretch"], key: "ideas", content: view =>
                {
                    foreach (var idea in Ideas)
                    {
                        view.Button([Button.GhostSm, "h-auto min-h-9 rounded-2xl bg-white px-4 py-2 text-left text-[0.95rem] leading-snug whitespace-normal shadow-md max-md:bg-muted max-md:shadow-none", ComeIn], idea, key: idea, onClick: async () => _draft.Value = idea);
                    }
                });
            }

            view.Composer(["default", "rounded-3xl border-0 bg-white shadow-xl max-md:shadow-none max-md:bg-muted"], key: "say",
                value: _draft.Value,
                placeholder: errand switch
                {
                    null or { Stage: Stage.Refused } => "What do you need?",
                    { Stage: Stage.Asking } => "Your answer",
                    { Stage: Stage.Done } => "Change something: a sauna is a must",
                    _ => "Skip the hotels. A sauna is a must",
                },
                ariaLabel: errand == null ? "What do you need?" : "Say something to the hares",
                maxRows: 3,
                busy: _isSending.Value || errand?.Stage == Stage.Briefing,
                onValueChange: async text => _draft.Value = text,
                onSubmit: SayAsync,
                onTalk: HearAsync,
                talkModel: SpeechRecognizerModel.WhisperLarge3Turbo);
        });
    }

    // ---------- the sheet ----------

    private void Sheet(UIView view, Errand? errand)
    {
        if (errand == null)
        {
            return;
        }

        view.Column(["gap-1"], key: "head", content: view =>
        {
            view.Heading(["text-2xl leading-tight font-extrabold tracking-tight text-balance"], text: errand.Brief?.Title ?? errand.Wish, level: 2);

            if (errand.Brief != null)
            {
                view.Text(["block text-[0.95rem] leading-snug text-muted-foreground"], key: "wish", text: $"“{errand.Wish}”");
            }
        });

        switch (errand.Stage)
        {
            case Stage.Briefing:
            {
                view.Text(["block text-lg font-semibold motion-[0:opacity-100,50:opacity-40,100:opacity-100] motion-duration-1200ms motion-loop"], key: "briefing", text: "The hares are listening");
                return;
            }

            case Stage.Asking:
            {
                view.Text(["block text-xl leading-snug font-bold text-balance", ComeIn], key: "question", text: errand.Question);
                return;
            }

            case Stage.Refused:
            {
                view.Text(["block text-xl leading-snug font-semibold text-balance", ComeIn], key: "refusal", text: errand.Refusal);
                Afterwards(view, errand);
                return;
            }
        }

        var picks = Judge.Pick(errand);

        if (errand.Handover?.Summary is { Length: > 0 } summary)
        {
            view.Text(["block text-lg leading-snug font-semibold text-pretty"], key: "summary", text: summary);
        }

        WhatChanged(view, errand);

        if (picks.Count == 0)
        {
            Tasks(view, errand);
            Afterwards(view, errand);
            return;
        }

        if (errand.Brief!.Conditions.Count > 0)
        {
            Table(view, errand, picks);
        }

        view.Text(["block text-base leading-snug text-muted-foreground"], key: "hint", text: "Press a sign or a fact to see the sentence it comes from.");

        for (var i = 0; i < picks.Count; i++)
        {
            Choice(view, errand, picks[i], i);
        }

        Handover(view, errand, picks);
        LeftBehind(view, errand, picks);
        Afterwards(view, errand);
        SmallPrint(view);
    }

    /// <summary>Who looks for what, until there is something to show.</summary>
    private static void Tasks(UIView view, Errand errand)
    {
        if (errand.Stage == Stage.Done)
        {
            view.Text(["block text-lg leading-snug font-semibold"], key: "empty", text: errand.Pages.All(p => p.State == PageState.Closed) ? "No page could be read this time. Send the hares again later." : errand.Pages.Any(p => p.State == PageState.Closed) ? "The hares found nothing, but some pages couldn't be read. Send them again." : "The hares came home with nothing. Try other words or fewer conditions.");
            return;
        }

        view.Column(["gap-3"], key: "tasks", content: view =>
        {
            for (var i = 0; i < errand.Brief!.Trails.Count; i++)
            {
                view.Row(["items-center gap-3 text-base"], key: $"{i}", content: view =>
                {
                    view.Box([$"h-6 w-2 shrink-0 rounded-full bg-[{Scarves[i % 4]}]"]);
                    view.Text(["min-w-0"], content: view =>
                    {
                        view.Text(["font-bold"], $"{Hares[i % 4]} ");
                        view.Text([], errand.Brief.Trails[i].Task);
                    });
                });
            }
        });
    }

    private static string ColourOf(Errand errand, Option option) => Scarves[(errand.PageOf(TownNodes.HouseOf(errand, option))?.Runner ?? 0) % Scarves.Length];

    private static void Medal(UIView view, Errand errand, Option option, int place, string size = "size-8 text-base") =>
        view.Box([$"grid shrink-0 place-items-center rounded-full pt-0.5 leading-none font-extrabold text-white {size} bg-[{ColourOf(errand, option)}]"], key: "medal", content: view => view.Text([], $"{place + 1}"));

    /// <summary>What the person asked for, and which choice has it.</summary>
    private void Table(UIView view, Errand errand, ImmutableList<Option> picks) =>
        view.Column(["gap-0 rounded-2xl bg-muted px-4 py-2"], key: "table", content: view =>
        {
            view.Row(["items-center gap-1 py-1.5"], key: "heads", content: view =>
            {
                view.Box(["flex-1"]);

                for (var i = 0; i < picks.Count; i++)
                {
                    var place = i;
                    view.Box(["grid w-11 place-items-center"], key: $"{picks[i].Id}", content: view => Medal(view, errand, picks[place], place, "size-6 text-sm"));
                }
            });

            foreach (var condition in errand.Brief!.Conditions)
            {
                view.Row(["items-center gap-1 border-t border-border"], key: condition.Id, content: view =>
                {
                    view.Text(["min-w-0 flex-1 py-2 text-[0.95rem] leading-tight font-semibold"], condition.IsMust ? condition.Label : $"{condition.Label} (nice to have)");

                    foreach (var pick in picks)
                    {
                        Sign(view, condition, pick);
                    }
                });
            }
        });

    private void Sign(UIView view, Condition condition, Option pick)
    {
        var verdict = Judge.Look(condition, pick);
        var (icon, look, words) = verdict.Met switch
        {
            Met.Yes => ("check", "bg-[#13795B] text-white", "met"),
            Met.No => ("x", "bg-[#E4472F] text-white", "not met"),
            _ => ("circle-help", "text-[#6F8783]", "couldn't tell"),
        };

        view.Button([Button.GhostSm, "h-11 w-11 shrink-0 p-0"], key: $"{pick.Id}", ariaLabel: $"{condition.Label}, {pick.Name}: {words}", disabled: verdict.Fact == null, disabledReason: "No page said anything about this", onClick: async () => _opened.Value = new Opened(pick.Id, verdict.Fact!.Id, condition.Id), content: view =>
            view.Box([$"grid size-6 place-items-center rounded-full {look}"], content: view => view.Icon([verdict.Met == Met.CantTell ? "size-5" : "size-4 stroke-[3]"], name: icon)));
    }

    private void Choice(UIView view, Errand errand, Option pick, int place) =>
        view.Column(["gap-3 border-t border-border pt-5", ComeIn], key: $"choice-{pick.Id}", content: view =>
        {
            view.Row(["items-start gap-3"], key: "name", content: view =>
            {
                Medal(view, errand, pick, place);
                view.Column(["min-w-0 flex-1 gap-0.5 pt-0.5"], content: view =>
                {
                    view.Heading(["text-xl leading-tight font-extrabold"], text: pick.Name, level: 3);

                    if (pick.Why.Length > 0)
                    {
                        view.Text(["block text-base leading-snug text-muted-foreground"], key: "why", text: pick.Why);
                    }
                });
            });

            view.Row(["flex-wrap gap-2"], key: "facts", content: view =>
            {
                foreach (var fact in Shortlist(errand, pick))
                {
                    FactButton(view, pick, fact);
                }
            });

            view.Row(["flex-wrap items-center gap-2"], key: "do", content: view =>
            {
                // The name of the site says where the press leads, whatever the page calls itself
                if (Links.PageOf(errand, pick) is { } page)
                {
                    view.Link([Button.SecondarySm, "max-w-full rounded-full"], key: "open", text: $"Open {Links.NameOf(page)}", href: page.Url, target: "_blank", rel: "noopener noreferrer nofollow", icon: "arrow-up-right", iconPosition: Align.End, ariaLabel: $"Open {Links.NameOf(page)}, where the hares read about {pick.Name}");
                }

                if (!IsVisiting && errand.Stage is Stage.Running or Stage.Paused or Stage.Done)
                {
                    view.Button([Button.GhostSm, "rounded-full"], "Look closer", key: "closer", icon: "search", ariaLabel: $"Look closer at {pick.Name}", onClick: async () => SendBack(pick.Id));
                    view.Button([Button.GhostSm, "rounded-full"], "Not this", key: "not", icon: "x", ariaLabel: $"Not {pick.Name}", onClick: async () => Out.Drop(pick.Id, "You didn't want it"));
                }
            });
        });

    /// <summary>The newest fact for each thing, what was asked for first. What says no more than the table is left out.</summary>
    private static IEnumerable<Fact> Shortlist(Errand errand, Option pick)
    {
        var order = errand.Brief!.Conditions.Select(c => c.Id).Append(Topic.Price).Append(Topic.Other).Append(Topic.Address).ToList();
        return pick.Facts.Where(f => order.Contains(f.About) && errand.Brief.Conditions.All(c => !string.Equals(c.Label, f.Value, StringComparison.OrdinalIgnoreCase))).OrderBy(f => order.IndexOf(f.About)).ThenByDescending(f => f.Trust == Trust.Checked)
            .DistinctBy(f => f.About is Topic.Other ? f.Label.ToLowerInvariant() : f.About).DistinctBy(f => f.Value.ToLowerInvariant()).Take(8);
    }

    private void FactButton(UIView view, Option pick, Fact fact)
    {
        var isGuess = fact.Trust == Trust.Guess;
        view.Button([Button.GhostSm, "h-auto min-h-9 max-w-full rounded-lg px-2.5 py-1.5 text-left whitespace-normal", isGuess ? "border border-dashed border-[#9DB3AF] text-muted-foreground" : "bg-[#FFF3D6] hover:bg-[#FFE9B5]"], key: $"fact-{fact.Id}", ariaLabel: $"{fact.Label}: {fact.Value}. {(isGuess ? "A guess. " : "")}See where it says so", onClick: async () => _opened.Value = new Opened(pick.Id, fact.Id, null), content: view =>
            view.Text(["text-[0.95rem] leading-snug font-semibold"], isGuess ? $"{fact.Value}?" : fact.Value));
    }

    // ---------- what is left for the person ----------

    private static void Handover(UIView view, Errand errand, ImmutableList<Option> picks)
    {
        var calls = picks.Where(p => p.Facts.Any(f => f.About is Topic.Phone or Topic.Email && f.Trust != Trust.Guess)).ToList();

        if (errand.Handover is not { } handover || (calls.Count == 0 && handover.Message.Length == 0))
        {
            return;
        }

        view.Column(["gap-3 border-t border-border pt-5"], key: "handover", content: view =>
        {
            view.Column(["gap-0.5"], key: "words", content: view =>
            {
                view.Heading(["text-lg font-extrabold"], text: "Over to you", level: 3);
                view.Text(["block text-base leading-snug text-muted-foreground"], "The hares never buy, book, sign in or send anything. That part is up to you.");
            });

            foreach (var pick in calls)
            {
                view.Column(["gap-0.5"], key: $"call-{pick.Id}", content: view =>
                {
                    view.Text(["block text-base font-bold"], key: "who", text: pick.Name);

                    foreach (var fact in pick.Facts.Where(f => f.About is Topic.Phone or Topic.Email && f.Trust != Trust.Guess).DistinctBy(f => f.About).OrderBy(f => f.About == Topic.Email))
                    {
                        view.Link(["w-fit py-1 text-lg font-bold text-foreground underline decoration-2 underline-offset-4"], key: $"{fact.Id}", text: fact.Value, href: fact.About == Topic.Phone ? $"tel:{new string([.. fact.Value.Where(c => char.IsAsciiDigit(c) || c == '+')])}" : $"mailto:{Uri.EscapeDataString(fact.Value).Replace("%40", "@", StringComparison.Ordinal)}");
                    }

                    if (pick.Facts.FindLast(f => f.About == Topic.Hours && f.Trust != Trust.Guess) is { } hours)
                    {
                        view.Text(["block text-base text-muted-foreground"], key: "hours", text: hours.Value);
                    }
                });
            }

            if (handover.Message.Length > 0)
            {
                view.CopyField(handover.Message, label: "A message to copy", key: "message", valueStyle: ["default", "whitespace-pre-wrap font-sans text-base leading-snug"]);
            }
        });
    }

    private void LeftBehind(UIView view, Errand errand, ImmutableList<Option> picks)
    {
        var rest = errand.Options.Where(o => !picks.Contains(o)).ToList();

        if (rest.Count == 0)
        {
            return;
        }

        view.Collapsible(["border-t border-border pt-4"], key: "rest", content: view =>
        {
            view.CollapsibleTrigger([Button.GhostMd, "w-full justify-between px-0 text-base font-bold"], content: view =>
            {
                view.Text([], $"Left behind: {rest.Count}");
                view.Icon(["size-5"], name: "chevron-down");
            });
            view.CollapsibleContent(["pt-1"], content: view => view.Column(["gap-2.5"], content: view =>
            {
                foreach (var option in rest)
                {
                    view.Row(["items-start justify-between gap-3 text-base leading-snug"], key: $"{option.Id}", content: view =>
                    {
                        view.Column(["min-w-0 gap-0"], content: view =>
                        {
                            view.Text(["block font-semibold"], option.Name);
                            view.Text(["block text-muted-foreground"], WhyLeft(errand, option));
                        });

                        if (option.Dropped.Length > 0 && !IsVisiting)
                        {
                            view.Button([Button.SecondarySm, "rounded-full"], "Bring back", ariaLabel: $"Bring back {option.Name}", onClick: async () => Out.Drop(option.Id, ""));
                        }
                    });
                }
            }));
        });
    }

    private static string WhyLeft(Errand errand, Option option) =>
        option.Dropped.Length > 0 ? option.Dropped
        : Judge.Against(errand.Brief!, option) is { } against ? Judge.Say(against.Condition, against.Verdict)
        : "Others fit better";

    private static void WhatChanged(UIView view, Errand errand)
    {
        if (errand is not { Earlier: { } earlier, Stage: Stage.Done })
        {
            return;
        }

        var news = Compare.With(earlier, errand);

        view.Column(["gap-1.5 rounded-2xl bg-[#FFF3D6] p-4", ComeIn], key: "news", content: view =>
        {
            view.Text(["block text-base font-extrabold"], news.Count == 0 ? $"No change found since {Day(earlier.SentAt)}" : $"Since {Day(earlier.SentAt)}");

            foreach (var item in news)
            {
                view.Text(["block text-base leading-snug"], key: $"{item.Kind}-{item.Option}-{item.Label}", text: item.Kind switch
                {
                    NewsKind.New => $"New: {item.Option}",
                    NewsKind.Gone => $"Not found any more: {item.Option}",
                    _ => $"{item.Option}, {item.Label}: {item.Before} → {item.Now}",
                });
            }
        });
    }

    // The page is in English wherever its server stands
    private static string Day(DateTimeOffset at) => at.ToString("d MMMM", CultureInfo.InvariantCulture);

    private void Afterwards(UIView view, Errand errand)
    {
        if (errand.Stage is not (Stage.Done or Stage.Refused))
        {
            return;
        }

        view.Row(["flex-wrap gap-2 border-t border-border pt-5"], key: "after", content: view =>
        {
            if (errand.Stage == Stage.Refused)
            {
                DeleteButton(view);
                return;
            }

            view.Button([Button.SecondaryMd, "rounded-full"], "Watch again", key: "replay", icon: "rotate-ccw", onClick: async () => _again.Value++);

            if (IsVisiting)
            {
                return;
            }

            view.Button([Button.SecondaryMd, "rounded-full"], "Share", key: "share", icon: "share-2", onClick: async () =>
            {
                _link.Value = await ShareAsync();
                _menu.Value = Menu.Share;
            });
            view.Button([Button.SecondaryMd, "rounded-full"], errand.Options.IsEmpty ? "Send again" : "Check for changes", key: "again", icon: "refresh-cw", onClick: SendAgainAsync);

            DeleteButton(view);
        });
    }

    private void DeleteButton(UIView view)
    {
        if (IsMine)
        {
            view.Button([Button.GhostMd, Button.Icon, "rounded-full"], key: "delete", icon: "trash-2", ariaLabel: "Delete this errand", onClick: async () => _menu.Value = Menu.Delete);
        }
    }

    private static void SmallPrint(UIView view) =>
        view.Text(["block text-sm leading-snug text-muted-foreground"], key: "small", text: "What you say goes to Anthropic, Google, OpenAI and Groq to be understood and searched for. They don't train on it.");
}
