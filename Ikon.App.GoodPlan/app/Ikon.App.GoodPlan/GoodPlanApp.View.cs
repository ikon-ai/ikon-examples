public partial class GoodPlanApp
{
    // The one frame of the app: a thick ink line, as around a comic panel
    private const string Ink = "border-[3px] border-foreground";
    private const string Title = "font-black leading-[1.05] tracking-tight text-balance";

    private bool IsBigScreen => _bigScreens.Contains(ReactiveScope.ClientId);

    /// <summary>The host's page is the loud one, so that a room full of phones doesn't echo. Everybody can switch theirs.</summary>
    private bool HasSound => _hasSound.Value ?? IsHost;

    private void Render(UIView view)
    {
        view.Column(["h-dvh w-full overflow-hidden text-foreground bg-background bg-[radial-gradient(circle,#F9B51B_22%,transparent_24%)] bg-[length:11px_11px]"], content: view =>
        {
            if (!InRoom)
            {
                AlbumPage(view);
                return;
            }

            var game = _game.Value;
            view.ComicCue(_cue.Value, HasSound);
            Header(view, game);

            if (_problem.Value is { } problem)
            {
                view.Box(["mx-auto w-full max-w-3xl shrink-0 px-4 pb-2"], key: "problem", content: view =>
                    view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            if (game.Phase == Phase.Tell)
            {
                Telling(view, game);
            }
            else
            {
                view.Column(["min-h-0 w-full flex-1 overflow-y-auto"], key: "middle", content: view =>
                    view.Column(["mx-auto my-auto w-full max-w-[84rem] gap-4 px-4 pb-4 md:gap-6 md:px-8 md:pb-8"], key: $"{game.Phase}-{game.Round}", content: view => Middle(view, game)));
            }

            CastingDialog(view, game);
            InviteDialog(view);
        });
    }

    private void Middle(UIView view, Game game)
    {
        switch (game.Phase)
        {
            case Phase.Plan:
                Planning(view, game);
                break;

            case Phase.Vote:
                Voting(view, game);
                break;

            case Phase.Score:
                Scoring(view, game);
                break;

            case Phase.Final:
                Ending(view, game);
                break;
        }
    }

    private void Header(UIView view, Game game)
    {
        var isPlanning = game.Phase == Phase.Plan;

        view.Row(["mx-auto w-full max-w-[84rem] shrink-0 items-center gap-2 px-4 py-2.5 md:px-8 md:py-4"], key: "header", content: view =>
        {
            view.Heading(["mr-auto whitespace-nowrap text-xl font-black tracking-tight md:text-2xl"], text: "Good Plan", level: isPlanning ? 2 : 1);

            if (game.Phase != Phase.Final)
            {
                view.Row(["mr-1 gap-1.5"], key: "rounds", props: new Dictionary<string, object> { ["aria-label"] = $"Round {game.Round + 1} of {Rules.Rounds}", ["role"] = "img" }, content: view =>
                {
                    for (var i = 0; i < Rules.Rounds; i++)
                    {
                        view.Box(["size-3 rounded-full border-2 border-foreground", i <= game.Round ? "bg-foreground" : "bg-card"], key: $"round-{i}");
                    }
                });
            }

            view.Button([Button.GhostMd, "size-10 p-0"], icon: HasSound ? "volume-2" : "volume-x", ariaLabel: HasSound ? "Turn the sound off" : "Turn the sound on", onClick: async () => _hasSound.Value = !HasSound);
            view.Button([Button.SecondaryMd, Ink, "bg-card"], "Invite", icon: "user-plus", onClick: async () => _isInviting.Value = true);
        });
    }

    private void Planning(UIView view, Game game)
    {
        var mine = game.StoryOf(ReactiveScope.UserId);

        view.Box(["grid w-full items-center gap-4 md:gap-10 lg:grid-cols-[1.3fr_1fr]"], content: view =>
        {
            Trouble(view, game.Situation, "aspect-[4/3] max-lg:max-h-[38dvh]");

            view.Column(["min-w-0 gap-4 md:gap-5"], content: view =>
            {
                view.Heading([Title, "text-2xl md:text-5xl"], key: "trouble", text: game.Situation.Text, level: 1);

                if (game.Situation.By.Length > 0)
                {
                    view.Text(["block text-muted-foreground"], $"By {game.Situation.By}");
                }

                if (IsBigScreen)
                {
                    BigScreen(view);
                }
                else if (mine != null)
                {
                    OwnPlan(view, mine);
                }
                else
                {
                    PlanBox(view);
                }

                People(view, game);
                HostRow(view, game);
            });
        });
    }

    private static void Trouble(UIView view, Situation situation, string shape) =>
        view.Box([$"relative w-full overflow-hidden rounded-2xl bg-card {Ink} {shape}"], key: $"picture-{situation.Id}", content: view =>
        {
            if (situation.Picture.Length > 0)
            {
                view.Image(["absolute inset-0 size-full object-cover motion-[0:opacity-0_scale-110,100:opacity-100_scale-100] motion-duration-700ms motion-ease-out"], src: situation.Picture, alt: situation.Text);
            }
            else
            {
                view.Row(["absolute inset-0 items-center justify-center gap-2 text-lg font-bold text-muted-foreground"], content: view =>
                {
                    view.Icon("pencil", ["motion-[0:rotate-0,50:rotate-[-18deg],100:rotate-0] motion-duration-600ms motion-loop"]);
                    view.Text([], "Drawing");
                });
            }
        });

    private void PlanBox(UIView view)
    {
        var isBusy = _busy.Value == "plan";

        view.Row(["items-end gap-3"], key: "plan-box", content: view =>
        {
            view.Button(["size-[4.5rem] shrink-0 overflow-hidden rounded-2xl p-0 bg-card", Ink], key: "me", ariaLabel: "Change your character", tooltip: "Change your character", onClick: async () => OpenCasting(), content: view =>
                view.Image(["size-full object-cover"], src: Mine.Url, alt: ""));
            view.Composer(["default", $"min-w-0 flex-1 rounded-2xl bg-card text-lg {Ink}"], key: "plan", value: _planDraft.Value, placeholder: "What's your plan?", ariaLabel: "What's your plan?", maxRows: 4, busy: isBusy, sendLabel: "Send your plan",
                onValueChange: async text => _planDraft.Value = Rules.Clean(text, Rules.LongestPlan) is var cut && text.Length > Rules.LongestPlan ? cut : text,
                onSubmit: SendPlanAsync,
                onTalk: async said => _planDraft.Value = Rules.Clean($"{_planDraft.Value} {said}", Rules.LongestPlan));
        });
    }

    private static void OwnPlan(UIView view, Story mine) =>
        view.Row(["items-center gap-3"], key: "own-plan", content: view =>
        {
            view.Image([$"size-[4.5rem] shrink-0 rounded-2xl object-cover bg-card {Ink}"], src: mine.Hero.Url, alt: mine.Name);
            view.Text([$"block min-w-0 rounded-2xl bg-card px-4 py-3 text-lg font-bold {Ink} motion-[0:scale-90,60:scale-103,100:scale-100] motion-duration-300ms"], mine.Plan.Text);
        });

    /// <summary>Who is here and whose plan is in, and the clock when somebody is still waited for.</summary>
    private void People(UIView view, Game game)
    {
        if (_here.Count < 2 && _bigScreens.Count == 0)
        {
            return;
        }

        view.Column(["gap-3"], key: "people", content: view =>
        {
            Clock(view, game, Rules.PlanSeconds);
            view.Row(["flex-wrap gap-2"], content: view =>
            {
                var people = Playing().Concat(game.Stories.Select(s => s.Who)).Distinct().Order().ToList();

                foreach (var id in people.Take(12))
                {
                    if (_me.ValueFor(id) is { } person)
                    {
                        var isIn = game.StoryOf(id) != null;
                        Face(view, id, person.Hero(), game.StoryOf(id)?.Name ?? person.Name, isIn ? "Ready" : "", isFaded: !isIn);
                    }
                }

                if (people.Count > 12)
                {
                    view.Text(["self-center font-bold"], $"+{people.Count - 12}");
                }
            });
        });
    }

    private static void Clock(UIView view, Game game, int seconds)
    {
        if (game.Ends is not { } ends)
        {
            return;
        }

        var left = Math.Max(0, (int)(ends - DateTimeOffset.UtcNow).TotalMilliseconds);
        var part = Math.Clamp(left / (seconds * 1000.0), 0, 1);
        view.Box([$"h-4 w-full overflow-hidden rounded-full bg-card {Ink}"], key: $"clock-{ends.ToUnixTimeSeconds()}", content: view =>
            view.Box(["h-full origin-left bg-brand-solid", $"motion-[0:scale-x-[{part.ToString("0.###", CultureInfo.InvariantCulture)}],100:scale-x-0] motion-duration-{left}ms motion-ease-linear motion-fill-forwards"]));
    }

    private static void Face(UIView view, string key, Hero hero, string name, string note, bool isFaded = false) =>
        view.Row([$"max-w-full items-center gap-2 rounded-full bg-card py-1 pl-1 pr-3.5 border-2 border-foreground", isFaded ? "opacity-60" : ""], key: key, content: view =>
        {
            view.Image(["size-8 shrink-0 rounded-full object-cover bg-muted"], src: hero.Url, alt: "");
            view.Text(["truncate font-bold"], name);

            if (note.Length > 0)
            {
                view.Icon("check", ["size-4 shrink-0"], ariaLabel: note);
            }
        });

    private void HostRow(UIView view, Game game)
    {
        if (!IsHost)
        {
            return;
        }

        view.Row(["flex-wrap items-center gap-2"], key: "host", content: view =>
        {
            if (game.Stories.Count > 0)
            {
                view.Button([Button.PrimaryMd], "Start now", onClick: async () => Skip());
                return;
            }

            view.Button([Button.GhostMd], "Other trouble", icon: "shuffle", onClick: async () => Swap());
            view.Select(ariaLabel: "The narrator's language", triggerStyle: ["default", "w-auto min-w-36 bg-card border-2 border-foreground"], value: _language.Value,
                options: [.. Languages.All.Select(l => new SelectOption(l.Code, l.Own))], onValueChange: async code => Speak(code));
        });
    }

    private void BigScreen(UIView view)
    {
        view.Row(["items-center gap-5"], key: "join", content: view =>
        {
            view.Box([$"shrink-0 rounded-2xl bg-white p-3 {Ink}"], content: view => view.QR(["size-40 xl:size-52"], value: InviteLink, size: 208, alt: "Join with a phone"));
            view.Text([Title, "text-2xl"], "Join with your phone and send a plan");
        });
    }

    private void Telling(UIView view, Game game)
    {
        var beat = _beat.Value;

        if (game.Stories.FirstOrDefault(s => s.Id == beat.StoryId) is not { } story)
        {
            return;
        }

        view.Comic(story, beat, HasSound, game.Situation.Picture, ["relative min-h-0 w-full flex-1"], key: "comic");
        view.Row(["mx-auto w-full max-w-[84rem] shrink-0 items-center justify-between gap-2 px-4 py-2.5 md:px-8"], key: "under", content: view =>
        {
            view.Text(["font-bold"], game.Stories.Count > 1 ? $"{game.Stories.ToList().IndexOf(story) + 1} of {game.Stories.Count}" : "");

            if (IsHost)
            {
                view.Row(["items-center gap-2"], content: view =>
                {
                    RemoveButton(view, story, () => RemoveAsync(story.Id));

                    if (IsHost)
                    {
                        view.Button([Button.SecondaryMd, Ink, "bg-card"], "Skip", icon: "skip-forward", onClick: async () => Skip());
                    }
                });
            }
        });
    }

    private static void RemoveButton(UIView view, Story story, Func<Task> remove, bool isSmall = false) =>
        view.AlertDialog(title: $"Remove {story.Name}'s comic?", description: "The comic is removed from the game and the album for good.", cancelLabel: "Cancel", actionLabel: "Remove", destructive: true, onAction: remove,
            trigger: view => view.Button([isSmall ? Button.OutlineErrorSm : Button.OutlineErrorMd, "border-2 bg-card"], isSmall ? null : "Remove", icon: "trash-2", ariaLabel: $"Remove {story.Name}'s comic"));

    private void Voting(UIView view, Game game)
    {
        var me = ReactiveScope.UserId;
        var voted = game.Votes.GetValueOrDefault(me);

        view.Heading([Title, "text-center text-3xl md:text-5xl"], text: "Which plan was the best?", level: 1);
        view.Box(["mx-auto w-full max-w-md"], content: view => Clock(view, game, Rules.VoteSeconds));
        view.Box(["grid w-full grid-cols-2 gap-3 md:gap-5", game.Stories.Count <= 3 ? "md:grid-cols-3" : "md:grid-cols-4"], content: view =>
        {
            foreach (var story in game.Stories)
            {
                var isMine = story.Who == me;
                var isChosen = voted == story.Who;
                view.Button([$"flex w-full flex-col items-stretch overflow-hidden rounded-2xl p-0 text-left whitespace-normal disabled:pointer-events-none disabled:opacity-60 {Ink}", isChosen ? "bg-foreground text-card" : "bg-card text-foreground"],
                    key: story.Id, disabled: isMine || IsBigScreen, ariaLabel: $"Vote for {story.Name}: {story.Plan.Text}", onClick: async () => Vote(story.Id), content: view =>
                    {
                        view.Image(["aspect-[4/3] w-full object-cover"], src: CoverOf(story), alt: "");
                        view.Column(["gap-0.5 px-3 py-2.5"], content: view =>
                        {
                            view.Text(["block text-base font-black leading-tight md:text-lg"], $"{(isChosen ? "✓ " : "")}{(isMine ? "Yours" : story.Name)}");
                            view.Text(["line-clamp-3 text-sm md:text-base"], story.Plan.Text);
                        });
                    });
            }
        });
    }

    private static string CoverOf(Story story) => story.Panels.Select(p => p.Picture).LastOrDefault(p => p.Length > 0) ?? story.Hero.Url;

    private void Scoring(UIView view, Game game)
    {
        var best = game.Stories.OrderByDescending(s => s.Votes).ThenByDescending(s => s.Points).FirstOrDefault();

        view.Box([best == null ? "mx-auto w-full max-w-xl" : "grid w-full items-center gap-5 md:gap-10 lg:grid-cols-[1.1fr_1fr]"], content: view =>
        {
            if (best != null)
            {
                view.Comic(best, null, HasSound, style: ["relative mx-auto aspect-square w-full max-w-[min(100%,68dvh)]"], key: best.Id);
            }

            view.Column(["min-w-0 gap-5"], content: view =>
            {
                view.Heading([Title, "text-3xl md:text-5xl"], text: best == null ? "No plans left" : best.Votes > 0 ? $"Best plan: {best.Name}" : best.Title, level: 1);
                Standings(view, game);
                NextBox(view, game);
            });
        });
    }

    private static void Standings(UIView view, Game game) =>
        view.Column(["gap-2"], key: "standings", content: view =>
        {
            foreach (var player in game.Standings.Take(8))
            {
                view.Row(["items-center gap-3 rounded-2xl border-2 border-foreground bg-card py-1.5 pl-1.5 pr-4"], key: player.Id, content: view =>
                {
                    view.Image(["size-11 shrink-0 rounded-xl object-cover bg-muted"], src: player.Hero.Url, alt: "");
                    view.Text(["min-w-0 flex-1 truncate text-lg font-bold"], player.Name);

                    if (player.Gained > 0 && game.Phase == Phase.Score)
                    {
                        view.Text(["font-bold text-brand-secondary"], $"+{player.Gained}");
                    }

                    view.Text(["min-w-12 text-right text-xl font-black tabular-nums"], $"{player.Score}");
                });
            }
        });

    /// <summary>What happens in the next round: anybody can write it, and the host goes on.</summary>
    private void NextBox(UIView view, Game game)
    {
        var isLast = Rules.IsLastRound(game);

        view.Column(["gap-3"], key: "next", content: view =>
        {
            if (!isLast && !IsBigScreen)
            {
                view.Composer(["default", $"w-full rounded-2xl bg-card {Ink}"], key: "trouble", value: _troubleDraft.Value, placeholder: "What goes wrong next?", ariaLabel: "What goes wrong next?", maxRows: 3, busy: _busy.Value == "trouble", sendLabel: "Send",
                    onValueChange: async text => _troubleDraft.Value = text, onSubmit: AddTroubleAsync, onTalk: async said => _troubleDraft.Value = $"{_troubleDraft.Value} {said}".Trim());
            }

            if (!isLast)
            {
                foreach (var situation in game.Waiting)
                {
                    view.Row(["items-center gap-3 rounded-2xl border-2 border-foreground bg-card p-1.5"], key: situation.Id, content: view =>
                    {
                        if (situation.Picture.Length > 0)
                        {
                            view.Image(["h-11 w-14 shrink-0 rounded-xl object-cover"], src: situation.Picture, alt: "");
                        }

                        view.Text(["min-w-0 flex-1 px-1 leading-tight"], situation.Text);

                        if (IsHost)
                        {
                            view.Button([Button.GhostSm], icon: "x", ariaLabel: $"Remove: {situation.Text}", onClick: () => RemoveWaitingAsync(situation));
                        }
                    });
                }
            }

            if (IsHost)
            {
                view.Button([Button.PrimaryLg, "w-full text-xl font-black"], isLast ? "See who won" : "Next round", onClick: async () => Next());
            }
            else
            {
                view.Text(["block text-muted-foreground"], isLast ? "The host shows who won." : "The host starts the next round.");
            }
        });
    }

    private void Ending(UIView view, Game game)
    {
        var isAlone = game.Players.Count == 1;

        view.Box(["grid w-full items-center gap-5 md:gap-10", isAlone ? "" : "lg:grid-cols-[1.3fr_1fr]"], key: "winner", content: view =>
        {
            Winner(view, game);

            if (!isAlone)
            {
                Standings(view, game);
            }
        });
        Comics(view, game.Album, CanRemove, story => RemoveAsync(story.Id));
        Shelf(view, _albumId.Value);
        SmallPrint(view);
    }

    private void Winner(UIView view, Game game)
    {
        var winners = Rules.Winners(game);
        view.Row(["flex-wrap items-center gap-4 md:gap-8"], content: view =>
        {
            foreach (var winner in winners.Take(3))
            {
                view.Image([$"size-28 shrink-0 rounded-2xl object-cover bg-card md:size-44 {Ink} motion-[0:scale-50_rotate-[-12deg],60:scale-110_rotate-3,100:scale-100_rotate-0] motion-duration-500ms"], key: winner.Id, src: winner.Hero.Url, alt: winner.Name);
            }

            view.Column(["min-w-0 flex-1 basis-60 gap-3"], content: view =>
            {
                view.Heading([Title, "text-4xl md:text-6xl"], text: winners.Count == 0 ? "Nobody won" : game.Players.Count == 1 ? $"{winners[0].Score} points" : $"{string.Join(" & ", winners.Select(w => w.Name))} {(winners.Count == 1 ? "wins" : "win")}", level: 1);
                view.Row(["flex-wrap gap-2"], content: view =>
                {
                    if (game.Album.Count > 0)
                    {
                        ShareButton(view, _albumId.Value);
                    }

                    if (IsHost)
                    {
                        view.Button([Button.SecondaryLg, Ink, "bg-card"], "Play again", onClick: async () => Again());
                    }
                });
            });
        });
    }

    private void ShareButton(UIView view, string albumId) =>
        view.ActionButton([Button.PrimaryLg], text: "Share the album", options: new ShareActionOptions { Title = "Good Plan", Text = "Our plans, and how they went", Url = app.JoinUrl(new { album = albumId }) });
}
