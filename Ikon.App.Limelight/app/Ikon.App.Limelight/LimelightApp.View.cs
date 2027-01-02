public partial class LimelightApp
{
    // Each contestant's colour. Dark words can be read on every one of them
    private static readonly string[] Colors = ["#FFC35A", "#FF8A70", "#7ED6C1", "#A9B8FF", "#F5A3D7", "#C5E06B", "#8FD3FF", "#E8C9A0"];
    private static readonly string[] Ideas = ["Animals behaving badly", "Finland", "Food nobody should eat", "The 90s", "Space"];

    /// <summary>This page is a big screen: it asked for the stage, and its person started the show.</summary>
    private bool OnStage => app.Clients[ReactiveScope.ClientId] is { } client && IsStage(client);

    private Contestant? Me => _show.Value.Find(ReactiveScope.UserId);

    private static string ColorOf(Contestant who) => Colors[who.Color % Colors.Length];

    private void Render(UIView view)
    {
        var show = _show.Value;
        var hasWall = OnStage || !InRoom;

        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            if (hasWall)
            {
                double? left = show.Phase is Phase.Ask or Phase.Pick ? Math.Max(0, (show.Ends - DateTimeOffset.UtcNow).TotalSeconds) : null;
                view.Wall(MoodOf(show), _sign.Value, left, show.Seconds);
            }

            view.Column(["absolute inset-0 px-4 pb-4 md:px-10 md:pb-8", hasWall ? "pt-[36dvh] landscape:max-lg:pt-4" : "pt-6"], key: "page", content: view =>
            {
                if (_problem.Value is { } problem)
                {
                    view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null, key: "problem");
                }

                view.Column(["mx-auto min-h-0 w-full max-w-5xl flex-1 overflow-y-auto"], key: "middle", content: view =>
                    view.Column(["my-auto w-full gap-3 md:gap-5"], key: $"{InRoom}-{show.Phase}-{show.At}", content: view => Middle(view, show)));

                About(view);

                if (InRoom && show.Phase is not (Phase.Lobby or Phase.Final) && show.Cast.Count > 0)
                {
                    Scores(view, show);
                }
            });
        });
    }

    private Mood MoodOf(Show show) => show.Phase switch
    {
        Phase.Lobby => _writing.Value ? Mood.Thinking : Mood.Idle,
        Phase.Judge => Mood.Thinking,
        Phase.Ask or Phase.Pick => Mood.Asking,
        Phase.Reveal or Phase.Final => Mood.Cheering,
        _ => Mood.Idle,
    };

    private void Middle(UIView view, Show show)
    {
        if (!InRoom)
        {
            Front(view);
        }
        else if (show.Topic.Length == 0 && !_writing.Value && !OnStage && Me == null)
        {
            view.Heading(["font-heading text-center text-4xl font-black uppercase"], text: "No show here", level: 1);
            view.Text(["text-center text-muted-foreground"], "Check the code on the big screen.");
            view.Button([Button.PrimaryLg, "self-center"], "Back", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
        }
        else if (Me == null && (!OnStage || _joiningHere.Value))
        {
            NameForm(view, show);
        }
        else if (show.Phase == Phase.Lobby)
        {
            Lobby(view, show);
        }
        else if (show.Phase == Phase.Final)
        {
            Final(view, show);
        }
        else if (show.Question is { } question)
        {
            Board(view, show, question);
        }
        else
        {
            HostSays(view, isBig: true);
        }
    }

    private void Front(UIView view)
    {
        view.Heading(["font-heading text-center text-6xl md:text-8xl font-black uppercase leading-none tracking-tight"], text: "Limelight", level: 1);
        view.Text(["block text-center text-lg text-muted-foreground"], "A live quiz show about anything, with a host who has opinions.");

        if (_spent.Value)
        {
            view.Text(["block text-center text-lg"], key: "spent", text: Allowance.WhyNot(Costly.Show, int.MaxValue)!);
        }
        else
        {
            TopicForm(view, StartRoomAsync, canTalk: true);
        }

        view.Row(["mx-auto items-center gap-2 pt-2"], content: view =>
        {
            view.TextField(["default", "w-32 uppercase"], bind: _codeDraft, placeholder: "Code", ariaLabel: "Code of a show", maxLength: CodeLength, onSubmit: async _ => await EnterRoomAsync());
            view.Button([Button.SecondaryMd], "Join", onClick: EnterRoomAsync);
        });
        AboutButton(view);
    }

    private void AboutButton(UIView view) =>
        view.Button([Button.GhostSm, "self-center text-muted-foreground"], "About and your data", key: "about", onClick: async () =>
        {
            _deleted.Value = false;
            _aboutOpen.Value = true;
        });

    private void About(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], key: "about-dialog", title: "About Limelight", open: _aboutOpen.Value, onOpenChange: async open => _aboutOpen.Value = open, content: view =>
        {
            if (!_aboutOpen.Value)
            {
                return;
            }

            view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(["block"], "Your name and your answers are shown to everybody in the room, and the host may say them aloud. First they are checked, and what isn't fit for a room is left out.");
                view.Text(["block"], "The topic, the names and the answers go to AI models of OpenAI, Google and xAI, which write, check, judge and speak the show. None of them trains on what it gets. They may keep it for up to 30 days, and Google for up to 90 when something looks like misuse. A topic that you say into the microphone is written down by a model that keeps nothing.");
                view.Text(["block"], $"Limelight keeps the name you last played under, to fill it in next time, and a count of what you used today. A name that isn't used for {Keeper.Lifetime.Days} days is deleted. Shows are not saved. A show ends when its screens close.");

                if (_deleted.Value)
                {
                    view.Text(["block font-semibold"], key: "deleted", text: InRoom ? "Your name is deleted, and you are out of this show. Today's count stays until tomorrow." : "Your name is deleted. Today's count stays until tomorrow.");
                }
                else
                {
                    view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data", key: "delete", icon: "trash-2", onClick: ForgetMeAsync);
                }
            });
        });

    /// <param name="canTalk">Listening costs money, so there is no microphone when the day's shows are used up.</param>
    private void TopicForm(UIView view, Func<string, Task> onTopic, bool canTalk)
    {
        view.Composer(["default", "mx-auto w-full max-w-xl rounded-2xl border-2 border-primary bg-card"], key: "topic", placeholder: "What is the show about?", ariaLabel: "What is the show about?", maxRows: 4, onSubmit: onTopic, onTalk: canTalk ? onTopic : null);
        view.Row(["flex-wrap justify-center gap-2"], key: "ideas", content: view =>
        {
            foreach (var idea in Ideas)
            {
                view.Button([Button.SecondarySm], idea, key: idea, onClick: () => onTopic(idea));
            }
        });
    }

    private void NameForm(UIView view, Show show)
    {
        view.Heading(["font-heading text-center text-4xl md:text-5xl font-black uppercase leading-none"], text: show.Topic.Length > 0 ? show.Topic : "Limelight", level: 1);
        view.Column(["mx-auto w-full max-w-sm gap-3"], content: view =>
        {
            view.TextField(["default", "h-14 text-center text-xl"], bind: _nameDraft, placeholder: "Your name", ariaLabel: "Your name", maxLength: Rules.LongestName, onSubmit: async _ => await JoinAsync());
            view.Button([Button.PrimaryLg, "w-full"], "Join", onClick: JoinAsync);
            view.Text(["block text-center text-sm text-muted-foreground"], "The room sees your name and your answers, and AI reads them.");
        });
        AboutButton(view);
    }

    private void Lobby(UIView view, Show show)
    {
        var isWritten = show.Questions.Count > 0;

        if (!OnStage)
        {
            view.Heading(["font-heading text-center text-5xl font-black uppercase leading-none"], text: $"You're in, {Me!.Name}", level: 1);
            view.Text(["block text-center text-lg text-muted-foreground"], "The show starts on the big screen.");
            AboutButton(view);
            return;
        }

        view.Heading(["font-heading text-center text-4xl md:text-6xl font-black uppercase leading-none line-clamp-2"], text: show.Topic.Length > 0 ? show.Topic : "Limelight", level: 1);

        if (_trouble.Value is { } trouble)
        {
            view.Alert(trouble, tone: SemanticTone.Error);

            if (!isWritten)
            {
                TopicForm(view, async topic => PrepareAnother(topic), canTalk: !_hostSpent.Value);
                return;
            }
        }

        var link = app.JoinUrl(new { room = app.SessionIdentity.Room });
        view.Row(["mx-auto items-center gap-5 md:gap-8"], content: view =>
        {
            view.Box(["shrink-0 rounded-xl bg-white p-2 md:p-3"], content: view => view.QR(["size-28 md:size-44"], value: link, size: 176, alt: "Join with a phone"));
            view.Column(["min-w-0 gap-1"], content: view =>
            {
                view.Text(["block text-muted-foreground"], "Join with your phone");
                view.Text(["block font-heading text-5xl md:text-7xl font-black tracking-widest"], app.SessionIdentity.Room!);
                view.CopyField(link, clamp: true, style: ["default", "w-full min-w-0 max-w-64"]);
            });
        });

        Names(view, show);
        view.Row(["flex-wrap items-center justify-center gap-3"], key: "start", content: view =>
        {
            if (Me == null)
            {
                view.Button([Button.SecondaryLg], "Play here", onClick: async () => _joiningHere.Value = true);
            }

            view.Button([Button.PrimaryLg], _writing.Value ? "Writing the questions" : "Start", disabled: WhyNotStart() != null, disabledReason: WhyNotStart(), onClick: async () => Start());
        });
    }

    private void Names(UIView view, Show show) =>
        view.Row(["flex-wrap justify-center gap-2"], key: "names", content: view =>
        {
            foreach (var who in show.Cast)
            {
                Chip(view, who, who.Name);
            }
        });

    private static void Chip(UIView view, Contestant who, string text, bool isMe = false) =>
        view.Text([$"shrink-0 rounded-full px-3 py-1 text-sm md:text-base font-bold text-background bg-[{ColorOf(who)}]", isMe ? "ring-2 ring-foreground ring-inset" : ""], key: who.Id, text: text);

    private void HostSays(UIView view, bool isBig)
    {
        if (OnStage && _said.Value.Length > 0)
        {
            view.Text([isBig ? "block text-center text-2xl md:text-4xl font-semibold leading-snug" : "block text-center text-base md:text-xl leading-snug"], key: "said", text: _said.Value);
        }
        else if (!OnStage)
        {
            view.Text(["block text-center text-lg text-muted-foreground"], "Look at the big screen.");
        }
    }

    private void Board(UIView view, Show show, Question question)
    {
        view.Heading(["font-heading text-center font-black leading-tight", show.Phase == Phase.Reveal ? "text-xl md:text-3xl" : question.Ask.Length > 90 ? "text-2xl md:text-4xl" : "text-3xl md:text-5xl"], text: question.Ask, level: 1);

        if (show.Phase == Phase.Reveal)
        {
            Answers(view, show, question);

            if (Me is { } me)
            {
                view.Text(["block text-center font-heading text-4xl md:text-5xl font-black", me.Gained > 0 ? "text-brand-secondary" : "text-muted-foreground"], key: "gained", text: me.Gained > 0 ? $"+{me.Gained}" : "No points");

                if (Rules.IsWritten(question.Kind) && show.Answers.TryGetValue(me.Id, out var mine) && mine.Fit != Fit.Yes)
                {
                    view.Text(["block text-center text-muted-foreground"], key: "left-out", text: mine.Fit == Fit.No ? "Your answer didn't pass the check, so the others didn't see it." : "Your answer couldn't be checked just now, so the others didn't see it.");
                }
            }

            if (OnStage)
            {
                HostSays(view, isBig: false);
            }
            else if (question.Fact.Length > 0)
            {
                view.Text(["block text-center text-muted-foreground"], question.Fact);
            }

            return;
        }

        if (show.Phase == Phase.Judge)
        {
            view.Text(["block text-center text-xl text-muted-foreground"], question.Kind == Kind.Bluff ? "Watt is shuffling the bluffs" : "Watt is judging");
            return;
        }

        if (question.Kind == Kind.Choice)
        {
            Options(view, show, question);
        }
        else if (show.Phase == Phase.Pick)
        {
            Claims(view, show);
        }
        else if (Me is { } me && !show.Answers.ContainsKey(me.Id))
        {
            OwnAnswer(view, question);
        }

        if (Me is { } waiting && (show.Phase == Phase.Pick ? show.Picks.ContainsKey(waiting.Id) : show.Answers.ContainsKey(waiting.Id)))
        {
            view.Text(["block text-center text-lg text-muted-foreground"], key: "sent", text: show.Phase == Phase.Ask && question.Kind != Kind.Choice ? $"Your answer: {show.Answers[waiting.Id].Text}" : "Waiting for the others");
        }
        else if (Me == null)
        {
            view.Text(["block text-center text-xl text-muted-foreground"], key: "how", text: How(show, question));
        }
    }

    private static string How(Show show, Question question) => question.Kind switch
    {
        Kind.Choice => "The quicker, the better",
        Kind.Number => "The closer, the better",
        Kind.Bluff => show.Phase == Phase.Pick ? "One of these is true" : "Write a false answer that the others will believe",
        _ => "Answer in one sentence. Watt is the judge",
    };

    private void OwnAnswer(UIView view, Question question) =>
        view.Column(["mx-auto w-full max-w-md gap-3"], key: "own", content: view =>
        {
            view.Text(["block text-center text-muted-foreground"], How(_show.Value, question));
            var most = question.Kind == Kind.Bluff ? Rules.LongestBluff : Rules.LongestAnswer;

            if (question.Kind == Kind.Words)
            {
                view.TextArea(["default", "text-lg"], bind: _answerDraft, rows: 3, maxLength: most, ariaLabel: "Your answer");
            }
            else
            {
                view.TextField(["default", "h-14 text-center text-xl"], bind: _answerDraft, maxLength: most, ariaLabel: "Your answer", placeholder: question.Unit, type: question.Kind == Kind.Number ? "number" : "text", onSubmit: AnswerAsync);
            }

            view.Button([Button.PrimaryLg, "w-full"], "Send", onClick: () => AnswerAsync(_answerDraft.Value));
        });

    private void Options(UIView view, Show show, Question question) =>
        view.Grid(["mx-auto grid w-full max-w-4xl grid-cols-1 gap-3 md:grid-cols-2 landscape:grid-cols-2"], key: "options", content: view =>
        {
            var mine = Me is { } me && show.Answers.TryGetValue(me.Id, out var answer) ? answer.Text : null;

            foreach (var option in question.Options)
            {
                Tile(view, option, option, mine == null && Me != null ? () => AnswerAsync(option) : null, isMine: mine == option, isRight: null, []);
            }
        });

    private void Claims(UIView view, Show show) =>
        view.Grid(["mx-auto grid w-full max-w-4xl grid-cols-1 gap-3 md:grid-cols-2 landscape:grid-cols-2"], key: "claims", content: view =>
        {
            var hasPicked = Me is { } me && show.Picks.ContainsKey(me.Id);

            for (var i = 0; i < show.Claims.Count; i++)
            {
                if (show.Claims[i].Text.Length == 0)
                {
                    continue;
                }

                var claim = i;
                var isOwn = Me is { } writer && show.Claims[i].By.Contains(writer.Id);
                Tile(view, $"claim-{i}", show.Claims[i].Text, Me != null && !hasPicked && !isOwn ? async () => Pick(claim) : null, isMine: hasPicked && show.Picks[Me!.Id] == i, isRight: null, [], note: isOwn ? "Yours" : "");
            }
        });

    /// <param name="isRight">Null while nobody may know yet.</param>
    private static void Tile(UIView view, string key, string text, Func<Task>? onPress, bool isMine, bool? isRight, IEnumerable<Contestant> chosenBy, string note = "")
    {
        string[] style =
        [
            "w-full rounded-2xl px-5 text-left font-semibold flex flex-col items-start justify-center gap-1.5 whitespace-normal",
            isRight == null ? "min-h-16 md:min-h-20 py-3 text-xl md:text-2xl" : "min-h-14 py-2 text-lg md:text-xl",
            isRight == true || isMine && isRight == null ? "bg-brand-solid text-background" : isRight == false ? "bg-card" : "bg-card text-foreground",
            isRight == false ? "text-muted-foreground" : "",
        ];

        void Content(UIView view)
        {
            view.Text(["block"], text);

            if (note.Length > 0)
            {
                view.Text(["block text-sm md:text-base font-normal"], note);
            }

            var names = chosenBy.ToList();

            if (names.Count > 0)
            {
                view.Row(["flex-wrap gap-1.5"], content: view =>
                {
                    foreach (var who in names)
                    {
                        Chip(view, who, who.Name);
                    }
                });
            }
        }

        if (onPress != null)
        {
            view.Button(style, key: key, onClick: onPress, content: Content);
        }
        else
        {
            view.Box(style, key: key, content: Content);
        }
    }

    private static void Answers(UIView view, Show show, Question question) =>
        view.Grid(["mx-auto grid w-full max-w-4xl grid-cols-1 gap-3", question.Kind is Kind.Choice or Kind.Bluff ? "md:grid-cols-2 landscape:grid-cols-2" : "max-w-2xl"], key: "answers", content: view =>
        {
            IEnumerable<Contestant> People(IEnumerable<string> ids) => ids.Select(show.Find).OfType<Contestant>();

            switch (question.Kind)
            {
                case Kind.Choice:
                    foreach (var option in question.Options)
                    {
                        Tile(view, option, option, null, false, option == question.Truth, People(show.Answers.Where(a => a.Value.Text == option).Select(a => a.Key)));
                    }

                    break;

                case Kind.Bluff:
                    for (var i = 0; i < show.Claims.Count; i++)
                    {
                        if (show.Claims[i].Text.Length == 0)
                        {
                            continue;
                        }

                        var by = string.Join(", ", People(show.Claims[i].By).Select(c => c.Name));
                        Tile(view, $"claim-{i}", show.Claims[i].Text, null, false, show.Claims[i].IsTrue, People(Rules.FooledBy(show, i)), note: by.Length > 0 ? $"A bluff by {by}" : "");
                    }

                    break;

                case Kind.Number:
                    Tile(view, "truth", question.Truth, null, false, true, []);
                    view.Row(["flex-wrap justify-center gap-2"], key: "guesses", content: view =>
                    {
                        foreach (var (id, answer) in show.Answers.OrderBy(a => Math.Abs(a.Value.Number - question.Number)).Take(8))
                        {
                            if (show.Find(id) is { } who)
                            {
                                Chip(view, who, $"{who.Name}  {Figure(answer.Number)}");
                            }
                        }
                    });
                    break;

                case Kind.Words:
                    // Only the answers that passed the check
                    var shown = show.Verdicts.Where(v => Rules.Shown(show, v.Who) != null).OrderByDescending(v => v.Points).ToList();

                    foreach (var verdict in shown.Take(4))
                    {
                        if (show.Find(verdict.Who) is { } who)
                        {
                            Tile(view, who.Id, Rules.Shown(show, who.Id)!, null, false, verdict == shown[0], [who], note: verdict.Comment);
                        }
                    }

                    break;
            }
        });

    private void Scores(UIView view, Show show) =>
        view.Row(["shrink-0 items-center justify-center gap-2 overflow-x-auto pt-3 [scrollbar-width:none]"], key: "scores", props: new Dictionary<string, object> { ["data-scroll-fade"] = "clear" }, content: view =>
        {
            foreach (var who in OnStage ? show.Standings.Take(8) : show.Standings.Where(c => c.Id == Me?.Id))
            {
                var isWaiting = show.Phase == Phase.Ask && show.Answers.ContainsKey(who.Id) || show.Phase == Phase.Pick && show.Picks.ContainsKey(who.Id);
                Chip(view, who, $"{(isWaiting ? "✓ " : "")}{show.PlaceOf(who)}. {who.Name}  {who.Score}");
            }

            if (OnStage)
            {
                view.Button([Button.GhostSm, "shrink-0"], "End the show", key: "end", onClick: async () => End());
            }
        });

    private void Final(UIView view, Show show)
    {
        var standings = show.Standings;

        if (!OnStage && Me is { } me)
        {
            view.Heading(["font-heading text-center text-6xl font-black uppercase leading-none"], text: show.PlaceOf(me) == 1 ? "You won" : $"Number {show.PlaceOf(me)}", level: 1);
            view.Text(["block text-center text-2xl"], $"{me.Score} points");
            return;
        }

        view.Heading(["font-heading text-center text-5xl md:text-7xl font-black uppercase leading-none"], text: standings.Count == 0 || standings[0].Score == 0 ? "Nobody wins" : standings.Count(c => show.PlaceOf(c) == 1) > 1 ? $"{Winners(show)} win" : $"{standings[0].Name} wins", level: 1);
        HostSays(view, isBig: false);
        view.Column(["mx-auto w-full max-w-md gap-2"], key: "podium", content: view =>
        {
            foreach (var who in standings.Take(5))
            {
                view.Row([$"items-center justify-between rounded-xl px-4 py-2 text-xl font-bold text-background bg-[{ColorOf(who)}]"], key: who.Id, content: view =>
                {
                    view.Text([], $"{show.PlaceOf(who)}. {who.Name}");
                    view.Text([], $"{who.Score}");
                });
            }
        });
        TopicForm(view, async topic => PrepareAnother(topic), canTalk: !_hostSpent.Value);
    }

    private void End()
    {
        RequireStage();

        lock (_gate)
        {
            _run.Cancel();
            _run = new CancellationTokenSource();
            Change(show => show with { Phase = Phase.Final });
        }

        _said.Value = "";
        Light(new Sign());
    }
}
