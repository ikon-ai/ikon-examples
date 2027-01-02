/// <summary>The frame of the page, and the pages before and between the duels.</summary>
public partial class RingerApp
{
    private const string Title = "font-heading font-extrabold leading-[1.08] tracking-tight text-balance";
    private const string Pill = "rounded-full";

    private string InviteLink => app.JoinUrl(new { room = app.SessionIdentity.Room });

    /// <summary>The host's page is the loud one, so that a room full of phones doesn't echo. Everybody can switch theirs.</summary>
    private bool HasSound => _hasSound.Value ?? (IsHost || !InRoom);

    private void Render(UIView view)
    {
        view.Column(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            if (!InRoom)
            {
                CardPage(view);
                return;
            }

            var game = _game.Value;
            var me = game.Find(ReactiveScope.UserId);
            Header(view, game);
            Problem(view);
            view.Column(["min-h-0 w-full flex-1 overflow-y-auto"], key: "middle", content: view =>
                view.Column(["mx-auto min-h-full w-full max-w-[88rem] px-4 pb-4 md:px-10 md:pb-8"], key: $"{game.Phase}-{game.Round}-{game.DuelIndex}-{me == null}", content: view => Middle(view, game, me)));
            Actor(view, game);
            InviteDialog(view);
        });
    }

    private void Middle(UIView view, Game game, Player? me)
    {
        if (game.Phase == Phase.Open)
        {
            OpenPage(view, game);
        }
        else if (me == null && !IsBigScreen && game.People.Count < Rules.MostPlayers && game.Phase != Phase.Final)
        {
            SitPage(view);
        }
        else
        {
            switch (game.Phase)
            {
                case Phase.Lobby:
                    LobbyPage(view, game, me);
                    break;
                case Phase.Write:
                    WritePage(view, game, me);
                    break;
                case Phase.Dress:
                    DressPage(view, game, me);
                    break;
                case Phase.Duel:
                    DuelPage(view, game);
                    break;
                case Phase.Table:
                    TablePage(view, game);
                    break;
                case Phase.Score:
                    ScorePage(view, game);
                    break;
                default:
                    FinalPage(view, game, me);
                    break;
            }
        }
    }

    /// <summary>The Ringer. In a duel it wears the face of the person, and everybody sees the same, so it gives nothing away.</summary>
    private void Actor(UIView view, Game game)
    {
        var who = game is { Phase: Phase.Duel or Phase.Open, Duel: { } duel, Beat: not Beat.Reveal } ? PlayerOf(game, duel) : null;
        var isFooled = game.Phase == Phase.Table
            ? game.Hunches.Values.Any(s => game.Seats[s].Who.Length > 0)
            : game.Duel is { Fooled: > 0 };
        var pose = game switch
        {
            { Phase: Phase.Duel or Phase.Open or Phase.Table, Beat: Beat.Reveal } => isFooled ? Pose.Proud : Pose.Sorry,
            { Phase: Phase.Duel or Phase.Open or Phase.Table, Beat: Beat.Hush } => Pose.Hush,
            { Phase: Phase.Duel or Phase.Open } => Pose.Face,
            { Phase: Phase.Write or Phase.Dress } => Pose.Peek,
            { Phase: Phase.Final } => Rules.DoesRingerWin(game) ? Pose.Proud : Pose.Idle,
            _ => Pose.Idle,
        };
        view.Stage(pose, _cue.Value, who?.Face, who == null ? Look.Ringer : Look.Inks[who.Color], HasSound, game.Phase is not (Phase.Open or Phase.Lobby) && game.Beat != Beat.Hush);
    }

    private Player? PlayerOf(Game game, Duel duel) => game.Phase == Phase.Open ? _library.WriterOf(duel).ToPlayer() : game.Find(duel.Who);

    private void Header(UIView view, Game game)
    {
        view.Row(["mx-auto w-full max-w-[88rem] shrink-0 items-center gap-2 px-4 py-3 md:px-10 md:py-5"], key: "header", content: view =>
        {
            var isPlaying = game.Phase is not (Phase.Open or Phase.Lobby or Phase.Final);
            view.Text(["font-heading text-lg font-extrabold tracking-tight md:text-2xl"], "Ringer");

            if (isPlaying)
            {
                view.Row(["ml-2 gap-1.5"], key: "rounds", props: new Dictionary<string, object> { ["aria-label"] = $"Round {game.Round + 1} of {game.Questions.Count}", ["role"] = "img" }, content: view =>
                {
                    for (var i = 0; i < game.Questions.Count; i++)
                    {
                        view.Box(["h-2.5 rounded-full", i == game.Round ? "w-7 bg-foreground" : i < game.Round ? "w-2.5 bg-foreground" : "w-2.5 bg-foreground/20"], key: $"round-{i}");
                    }
                });
            }

            view.Box(["flex-1"]);

            if (IsHost && isPlaying)
            {
                view.Button([Button.GhostMd, Pill, "size-10 p-0"], icon: "skip-forward", ariaLabel: "Skip", onClick: async () => Skip());
            }

            view.Button([Button.GhostMd, Pill, "size-10 p-0"], icon: HasSound ? "volume-2" : "volume-x", ariaLabel: HasSound ? "Turn the sound off" : "Turn the sound on", onClick: async () => _hasSound.Value = !HasSound);

            if (isPlaying)
            {
                view.Button([Button.GhostMd, Pill, "size-10 p-0"], icon: "user-plus", ariaLabel: "Invite", onClick: async () => _isInviting.Value = true);
            }
            else
            {
                view.Button([Button.PrimaryMd, Pill], "Invite", icon: "user-plus", onClick: async () => _isInviting.Value = true);
            }
        });
    }

    private void Problem(UIView view)
    {
        if (_problem.Value is { } problem)
        {
            view.Box(["mx-auto w-full max-w-xl shrink-0 px-4 pb-2"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
        }
    }

    /// <summary>A person as a round of their colour with the face they drew.</summary>
    private static void Face(UIView view, Player player, string size = "size-12", string? key = null) =>
        view.Box([$"relative grid shrink-0 place-items-center overflow-hidden rounded-full {size}", $"bg-[{Look.Inks[player.Color]}]"], key: key, content: view =>
        {
            if (player.Face.Count > 0)
            {
                view.Ink(["absolute inset-[4%]"], player.Face, "", isBold: true);
            }
            else
            {
                view.Text(["font-heading text-lg font-extrabold"], Look.InitialOf(player.Name));
            }
        });

    private void SitPage(UIView view)
    {
        var color = Look.Inks[Enumerable.Range(0, Look.Inks.Count).FirstOrDefault(c => _game.Value.People.All(p => p.Color != c))];
        view.Box(["m-auto grid w-full max-w-4xl items-center gap-4 py-2 md:grid-cols-[1fr_1.1fr] md:gap-10"], content: view =>
        {
            view.Column(["gap-3 md:gap-5"], content: view =>
            {
                view.Heading([Title, "text-2xl md:text-5xl"], text: "Draw your face", level: 1);
                view.TextField(label: "Name", bind: _nameDraft, maxLength: Rules.LongestName, autoComplete: "nickname");
                Promise(view);
            });
            view.Column(["items-stretch gap-2"], content: view =>
            {
                view.Pad(["w-full"], color, "Sit down", _busy.Value == "sit", ink => SitAsync(_nameDraft.Value, ink), "face");
                view.Button([Button.LinkMd, "self-center"], "Sit down without a face", onClick: () => SitAsync(_nameDraft.Value, []));
            });
        });
    }

    /// <summary>What everybody is told about what the Ringer learns.</summary>
    private void Promise(UIView view) =>
        view.Column(["items-start gap-1"], key: "promise", content: view =>
        {
            view.Text(["block text-sm leading-snug text-muted-foreground md:text-base"], "An AI, the Ringer, learns how you write here. It forgets everything when you all leave.");
            EraseButton(view);
        });

    private void EraseButton(UIView view) =>
        view.AlertDialog(title: "Delete your data?", description: "Your name, face, lines and cards go for good, and the links to your cards stop working.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync, key: "erase",
            trigger: view => view.Button([Button.LinkSm, "px-0 text-muted-foreground"], "Delete my data"));

    private void LobbyPage(UIView view, Game game, Player? me)
    {
        view.Box(["my-auto grid w-full items-center gap-5 md:gap-12 lg:grid-cols-[1.25fr_1fr]"], content: view =>
        {
            view.Column(["min-w-0 gap-4 md:gap-6"], content: view =>
            {
                view.Spot(["h-28 w-full lg:hidden"], "spot-phone");
                view.Heading([Title, "text-3xl md:text-6xl"], text: "One of you will be a machine", level: 1);
                Table(view, game);

                if (me != null)
                {
                    HelloBox(view, me);
                }

                view.Row(["flex-wrap items-center gap-3"], key: "start", content: view =>
                {
                    if (IsHost && game.People.Count > 0)
                    {
                        view.Button([Button.PrimaryLg, Pill, "px-10 text-lg"], "Start", onClick: StartAsync);
                    }
                    else if (!IsHost)
                    {
                        view.Text(["font-semibold"], "The host starts the game.");
                    }

                    if (IsHost && game.People.Count >= Rules.FewestPeople)
                    {
                        view.Select(ariaLabel: "The language of the questions", triggerStyle: ["default", "h-12 w-auto min-w-36 rounded-full bg-card px-5"], value: _language.Value,
                            options: [.. Languages.All.Select(l => new SelectOption(l.Code, l.Own))], onValueChange: async code => Speak(code));
                    }

                    if (game.People.Count is > 0 and < Rules.FewestPeople)
                    {
                        view.Text(["text-muted-foreground"], "Made-up characters fill the empty chairs.");
                    }
                });
                Promise(view);
            });
            view.Column(["items-center gap-3 max-lg:hidden"], content: view =>
            {
                view.Spot(["h-44 w-full"]);
                view.Box(["rounded-3xl bg-white p-5"], content: view => view.QR(["size-60"], value: InviteLink, size: 240, alt: "Join with a phone"));
                view.Text(["font-semibold"], "Scan to join");

                if (IsHost && me == null)
                {
                    view.Text(["text-muted-foreground"], IsBigScreen ? "This is the big screen." : "");
                }
            });
        });
    }

    private void HelloBox(UIView view, Player me)
    {
        if (me.Samples.Count > 1)
        {
            return;
        }

        view.Composer(["default", $"w-full max-w-2xl bg-card"], key: "hello", value: _draft.Value, placeholder: me.Samples.Count == 0 ? "Say hello to the table" : "And how was your day?", ariaLabel: "Say hello to the table", maxRows: 3,
            busy: _busy.Value == "greet", sendLabel: "Send", onValueChange: async text => _draft.Value = Cut(text, Rules.LongestAnswer), onSubmit: GreetAsync);
    }

    private static string Cut(string text, int most) => text.Length > most ? Rules.Clean(text, most) : text;

    /// <summary>Who sits at the table, with what they last said there.</summary>
    private static void Table(UIView view, Game game) =>
        view.Box(["grid w-full gap-x-5 gap-y-3 md:grid-cols-2"], key: "table", content: view =>
        {
            foreach (var player in game.Players)
            {
                view.Row(["max-w-full items-center gap-2.5 motion-[0:scale-0,60:scale-110,100:scale-100] motion-duration-400ms"], key: player.Id, content: view =>
                {
                    Face(view, player, "size-14 md:size-16");
                    view.Column(["min-w-0 max-w-64"], content: view =>
                    {
                        view.Text(["block truncate font-heading text-sm font-bold md:text-base"], player.Name);

                        if (player.Samples.LastOrDefault(s => !s.Answer.IsDrawing) is { } said)
                        {
                            view.Text(["line-clamp-2 text-sm leading-tight"], said.Answer.Text);
                        }
                    });
                });
            }
        });

    private void WritePage(UIView view, Game game, Player? me)
    {
        var question = game.Question!;
        var isDrawing = question.Kind == Kind.Draw;
        var isIn = me != null && game.Answers.ContainsKey(me.Id);
        view.Box([$"my-auto grid w-full items-center gap-3 md:gap-10 {(isDrawing && !isIn && !IsBigScreen ? "lg:grid-cols-2" : "lg:grid-cols-[1.4fr_1fr]")}"], content: view =>
        {
            view.Column(["min-w-0 gap-3 md:gap-6"], content: view =>
            {
                view.Text(["block font-semibold text-muted-foreground md:text-xl"], question.Kind switch
                {
                    Kind.Say => "Say it aloud. The others only see your words in writing.",
                    Kind.Table => "Last round. The Ringer answers too, under a made-up name.",
                    _ => question.By.Length > 0 ? $"{question.By} asks" : $"Round {game.Round + 1}",
                });
                view.Heading([Title, isDrawing ? "text-2xl md:text-5xl" : "text-3xl md:text-6xl"], text: question.Text, level: 1);
                Clock(view, game, Rules.SecondsFor(question.Kind));

                if (me != null && !isDrawing && !isIn)
                {
                    AnswerBox(view, question.Kind);
                }
                else if (me != null && isIn)
                {
                    Review(view, game, me);
                }

                WhoIsIn(view, game);
            });

            if (me != null && isDrawing && !isIn)
            {
                view.Pad(["mx-auto w-full max-w-[34rem]"], Look.Inks[me.Color], "Done", _busy.Value == "answer", DrawAsync, $"pad-{game.Round}");
            }
            else
            {
                view.Spot(["h-32 w-full md:h-64 lg:h-[24rem]"]);
            }
        });
    }

    private void AnswerBox(UIView view, Kind kind) =>
        view.Composer(["default", "w-full bg-card text-lg md:text-xl"], key: "answer", value: _draft.Value, placeholder: kind == Kind.Say ? "Hold the microphone and talk" : "Your answer", ariaLabel: "Your answer", maxRows: 4,
            busy: _busy.Value == "answer", sendLabel: "Send your answer", autoFocus: true, onValueChange: async text => _draft.Value = Cut(text, Rules.LongestAnswer), onSubmit: AnswerAsync,
            onTalk: async said => _draft.Value = Rules.Clean($"{_draft.Value} {said}", Rules.LongestAnswer), talkModel: Ears);

    /// <summary>What a person sees after their answer: an imitation of them that only they can see, or a way to ask something.</summary>
    private void Review(UIView view, Game game, Player me)
    {
        if (Rules.ReviewOf(game, me.Id) is { IsApproved: false, SeenAt: not null } forgery)
        {
            view.Column(["gap-3 rounded-3xl bg-card px-6 py-6 md:px-7"], key: "review", content: view =>
            {
                view.Text(["block font-heading text-sm font-bold md:text-base"], "Only you see this. The Ringer pretending to be you:");

                if (forgery.Drafts[0].IsDrawing)
                {
                    view.Ink(["aspect-square w-full max-w-[min(13rem,24dvh)] self-center"], forgery.Drafts[0].Ink, "The Ringer's drawing");
                }
                else
                {
                    view.Text(["block text-xl font-semibold leading-snug md:text-2xl"], forgery.Drafts[0].Text);
                }

                view.Row(["flex-wrap gap-2"], content: view =>
                {
                    view.Button([Button.PrimaryMd, Pill], "Let the others see it", onClick: async () => Approve());
                    view.Button([Button.OutlineMd, Pill], "Throw away", icon: "trash-2", onClick: async () => Throw());
                });
            });
            return;
        }

        if (game.Phase == Phase.Write && Rules.WhyNotAsk(game, "A question") == null)
        {
            view.Composer(["default", "w-full bg-card"], key: "ask", value: _questionDraft.Value, placeholder: "Write a question for a later round", ariaLabel: "A question for a later round", maxRows: 3, busy: _busy.Value == "ask", sendLabel: "Send",
                onValueChange: async text => _questionDraft.Value = Cut(text, Rules.LongestQuestion), onSubmit: AskAsync);
        }
    }

    private static void WhoIsIn(UIView view, Game game) =>
        view.Row(["flex-wrap gap-2"], key: "in", content: view =>
        {
            foreach (var player in game.Players.Where(p => !p.IsMadeUp || game.Question!.Kind != Kind.Draw))
            {
                var isIn = game.Answers.ContainsKey(player.Id);
                view.Box([isIn ? "motion-[0:translate-y-0,40:-translate-y-3,100:translate-y-0] motion-duration-400ms" : "opacity-35"], key: $"{player.Id}-{isIn}", ariaLabel: $"{player.Name}{(isIn ? " is ready" : "")}", content: view => Face(view, player, "size-11 md:size-14"));
            }
        });

    private static void Clock(UIView view, Game game, int seconds)
    {
        if (game.Ends is not { } ends)
        {
            return;
        }

        var left = Math.Max(0, (int)(ends - DateTimeOffset.UtcNow).TotalMilliseconds);
        var part = Math.Clamp(left / (seconds * 1000.0), 0, 1);
        view.Box(["h-2.5 w-full overflow-hidden rounded-full bg-foreground/15"], key: $"clock-{ends.ToUnixTimeSeconds()}", content: view =>
            view.Box(["h-full origin-left rounded-full bg-foreground", $"motion-[0:scale-x-[{part.ToString("0.###", CultureInfo.InvariantCulture)}],100:scale-x-0] motion-duration-{left}ms motion-ease-linear motion-fill-forwards"]));
    }

    private void DressPage(UIView view, Game game, Player? me) =>
        view.Column(["m-auto w-full max-w-3xl items-center gap-5 text-center"], content: view =>
        {
            var isReviewing = me != null && Rules.ReviewOf(game, me.Id) != null;
            view.Spot(["w-full", isReviewing ? "h-36 md:h-52" : "h-52 md:h-96"]);
            view.Heading([Title, isReviewing ? "text-2xl md:text-4xl" : "text-3xl md:text-6xl"], text: game.Question!.Kind == Kind.Table ? "The Ringer takes a chair" : "The Ringer is changing", level: 1);

            if (me != null)
            {
                view.Box(["w-full max-w-xl text-left"], content: view => Review(view, game, me));
            }
        });

    private void InviteDialog(UIView view) =>
        view.Dialog(open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, title: "Invite", contentStyle: ["default", "max-w-sm bg-card"], content: view =>
        {
            view.Column(["items-center gap-4"], content: view =>
            {
                view.QR(["size-56"], value: InviteLink, size: 224, alt: "Join with a phone");
                view.CopyField(InviteLink, clamp: true, style: ["default", "w-full min-w-0"]);

                if (IsHost && _game.Value.Phase is Phase.Open or Phase.Lobby)
                {
                    view.Button([Button.SecondaryMd, "w-full"], IsBigScreen ? "Play on this screen too" : "Use this as the big screen", onClick: async () => SwitchBigScreen());
                }
            });
        });

    private void SwitchBigScreen()
    {
        if (!_bigScreens.Remove(ReactiveScope.ClientId))
        {
            _bigScreens.Add(ReactiveScope.ClientId);
            ToLobby();
            var id = ReactiveScope.UserId;
            Change(g => Rules.Leave(g, id));
        }

        _isInviting.Value = false;
    }
}
