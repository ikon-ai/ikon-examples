public partial class ChalkApp
{
    private static readonly SelectOption[] LevelOptions = [.. Steps.Levels.Select(l => new SelectOption(l, l == "Adult" ? l : $"Age {l}"))];

    private void Render(UIView view)
    {
        if (Room.Length == 0)
        {
            view.Box(["relative h-dvh w-full overflow-hidden bg-background"], content: view => view.Pavement(["absolute inset-0"]));
            return;
        }

        var isHome = _phase.Value == Phase.Home;

        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            view.Pavement(["absolute inset-0"]);
            view.Column(["absolute inset-0"], key: "page", content: view =>
            {
                Top(view, isHome);

                if (isHome)
                {
                    Home(view);
                    return;
                }

                var drawing = _drawing.Value;
                view.Board(["min-h-0 w-full flex-1"], drawing.Scene, drawing.Number, drawing.Shown, drawing.Scene == null ? _title.Value : "", _goal.Value, _cheers.Value, _phase.Value == Phase.Done ? _note.Value : "", isThinking: _phase.Value == Phase.Thinking, key: "board");

                if (!_isWall.Value)
                {
                    Bottom(view);
                }
            });
        });
    }

    private void Top(UIView view, bool isHome) =>
        view.Row(["relative z-10 w-full shrink-0 items-center justify-between gap-2 px-3 pt-3 md:px-6 md:pt-5"], key: "top", content: view =>
        {
            if (isHome || _isWall.Value)
            {
                view.Text(["px-2 text-2xl font-heading font-bold"], "Chalk");
            }
            else
            {
                view.Button(["size-10 rounded-full bg-transparent p-0 text-foreground hover:bg-white/15"], icon: "arrow-left", ariaLabel: "Home", key: "home", onClick: async () => GoHome());
            }

            if (_isWall.Value)
            {
                view.Box(["rounded-xl bg-white p-2"], content: view => view.QR(["size-24"], value: app.JoinUrl(new { room = Room }), size: 96, alt: "Join with a phone"));
                return;
            }

            view.Row(["items-center gap-2"], content: view =>
            {
                view.Select(triggerStyle: ["default", "h-10 w-auto gap-1 rounded-full border-0 bg-white/15 px-4 text-foreground"], ariaLabel: "Who is it for?", options: LevelOptions, value: _level.Value, onValueChange: async level => SetLevel(level), key: "level");
                Invite(view);
            });
        });

    // There is one teacher at the board, who talks to everybody
    private void SetLevel(string? level) => _level.Value = Steps.Levels.Contains(level) ? level! : _level.Value;

    private void Invite(UIView view)
    {
        var lesson = _lessonId.Value;

        view.Popover(align: Align.End, key: "invite", contentStyle: ["w-72 rounded-2xl bg-card p-5 text-card-foreground shadow-xl"],
            trigger: view => view.Button(["h-10 gap-2 rounded-full bg-white/15 px-4 font-semibold text-foreground hover:bg-white/25"], key: "open", ariaLabel: "Invite", content: view =>
            {
                view.Icon(["size-4"], name: "users");
                view.Text(["ml-2 max-md:hidden"], app.Clients.Count > 1 ? $"{app.Clients.Count} here" : "Invite");
            }),
            content: view => view.Column(["gap-4"], content: view =>
            {
                var here = app.JoinUrl(new { room = Room });
                view.Box(["self-center rounded-xl bg-white"], content: view => view.QR(["size-44"], value: here, size: 176, alt: "Link to this board"));
                view.CopyField(here, label: "Link to join this board", clamp: true);

                if (lesson != null)
                {
                    view.CopyField(app.JoinUrl(new { lesson }), label: "Link to open this lesson again", clamp: true, key: "lesson");
                }

                view.Button(["h-11 w-full rounded-full bg-muted font-semibold text-card-foreground hover:bg-border"], "Big screen", onClick: () => ClientFunctions.OpenExternalUrlAsync(app.JoinUrl(new { room = Room, wall = 1 })), key: "wall");
            }));
    }

    private void Home(UIView view) =>
        view.Column(["min-h-0 w-full flex-1 overflow-y-auto px-4 pb-6"], key: "front", content: view =>
            view.Column(["mx-auto my-auto w-full max-w-4xl items-center gap-5 py-4 md:gap-8"], content: view =>
            {
                Problem(view);
                view.Heading(["text-balance text-center text-4xl font-heading font-bold leading-tight md:text-6xl"], text: "What do you want to understand?", level: 1);

                if (!_isWall.Value)
                {
                    Composer(view, "Why is the sky blue?", autoFocus: true);
                }

                view.Row(["w-full gap-3 max-md:flex-col md:gap-5"], key: "ready", content: view =>
                {
                    foreach (var lesson in _ready)
                    {
                        ReadyCard(view, lesson);
                    }
                });

                Shelf(view);

                if (!_isWall.Value)
                {
                    view.AlertDialog(title: "Delete your data?", description: "Your lessons and their voices go for good, also from the shelves of others, and their links stop working.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync, key: "erase",
                        trigger: view => view.Button([Quiet], "Delete my data"));
                }

                view.Text(["text-xs text-foreground/70"], "Letters: Shantell Sans and Albert Sans, SIL Open Font License", key: "credits");
            }));

    private void ReadyCard(UIView view, Lesson lesson) =>
        view.Button(["h-auto min-w-0 flex-1 rounded-3xl bg-white/10 p-3 text-left text-foreground transition-colors hover:bg-white/20 md:p-4"], key: lesson.Id, ariaLabel: lesson.Title, onClick: () => OpenAsync(lesson.Id), content: view =>
        {
            view.Box(["flex w-full items-center gap-3 md:flex-col md:items-stretch"], content: view =>
            {
                var scene = _previews[lesson.Id];
                view.Board(["pointer-events-none h-24 w-32 shrink-0 md:h-44 md:w-full"], scene, 1, scene.Parts, isPreview: true);
                view.Text(["min-w-0 flex-1 whitespace-normal text-lg font-semibold leading-snug md:text-xl"], lesson.Title);
            });
        });

    /// <summary>The drawing of a lesson's first goal, solved.</summary>
    private static Scene Preview(Lesson lesson)
    {
        var scene = Scene.Read(lesson.Steps[0].Board);
        return lesson.Steps.FirstOrDefault(s => s.HasGoal) is { } step ? scene.From(Goal.Of(step.Goal, scene).Solution) : scene;
    }

    private const string Cross = "size-9 rounded-full bg-transparent p-0 text-inherit opacity-70 hover:opacity-100";
    private const string Quiet = "h-10 rounded-full bg-transparent px-4 text-sm text-foreground/80 hover:bg-white/15";

    private void Shelf(UIView view)
    {
        var shelf = _shelf.Value;

        if (shelf.Count == 0 || _isWall.Value)
        {
            return;
        }

        view.Column(["w-full gap-3"], key: "shelf", content: view =>
        {
            view.Heading(["text-lg font-heading font-bold"], text: "Your lessons", level: 2);
            view.Row(["flex-wrap gap-2"], content: view =>
            {
                foreach (var kept in shelf)
                {
                    view.Row(["max-w-full items-center rounded-full", kept.IsDue ? "bg-brand-solid text-primary-foreground" : "bg-white/10 text-foreground"], key: kept.Id, content: view =>
                    {
                        view.Button(["h-10 min-w-0 gap-2 rounded-full bg-transparent pl-4 pr-1 font-medium text-inherit"], key: "open", ariaLabel: kept.IsDue ? $"Remember: {kept.Title}" : kept.Title, onClick: () => OpenAsync(kept.Id, kept.IsDue), content: view =>
                        {
                            view.Row(["min-w-0 items-center gap-2"], content: view =>
                            {
                                if (kept.IsDue)
                                {
                                    view.Text(["shrink-0 font-bold"], "Remember?");
                                }

                                view.Text(["truncate"], kept.Title);
                            });
                        });

                        if (kept.IsMine)
                        {
                            view.AlertDialog(title: "Delete this lesson?", description: "It goes for good, also from the shelves of others, and its link stops working.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: () => ForgetAsync(kept.Id), key: "forget",
                                trigger: view => view.Button([Cross], icon: "x", ariaLabel: $"Delete {kept.Title}"));
                        }
                        else
                        {
                            view.Button([Cross], icon: "x", key: "forget", ariaLabel: $"Remove {kept.Title} from your lessons", onClick: () => ForgetAsync(kept.Id));
                        }
                    });
                }
            });
        });
    }

    private void Problem(UIView view)
    {
        if (_problem.Value is { } problem)
        {
            view.Row(["w-full max-w-2xl items-center gap-2 self-center rounded-2xl bg-card py-3 pl-5 pr-2 text-card-foreground shadow-lg"], key: "problem", content: view =>
            {
                view.Text(["min-w-0 flex-1 font-medium"], problem);
                view.Button(["size-10 shrink-0 rounded-full bg-transparent p-0 text-card-foreground hover:bg-muted"], icon: "x", ariaLabel: "Close", key: "close", onClick: async () => _problem.Value = null);
            });
        }
    }

    private void Bottom(UIView view) =>
        view.Column(["relative z-10 mx-auto w-full max-w-2xl shrink-0 gap-2 px-3 pb-3 md:pb-6"], key: "bottom", content: view =>
        {
            Problem(view);
            view.Row(["flex-wrap items-center justify-center gap-2"], key: "actions", content: Actions);
            Composer(view, _phase.Value == Phase.Done ? "Ask something else" : "Ask anything, any time", autoFocus: false);
        });

    private void Actions(UIView view)
    {
        var chip = "h-10 gap-2 rounded-full bg-white/15 px-4 font-semibold text-foreground hover:bg-white/25";
        var main = "h-10 gap-2 rounded-full bg-brand-solid px-5 font-semibold text-primary-foreground";

        if (_ring.Value.Count > 0)
        {
            view.Button([main], "What's this?", key: "ring", onClick: async () => Ask("What's this?"));
        }

        switch (_phase.Value)
        {
            case Phase.Teaching:
                view.Button([chip], icon: "pause", ariaLabel: "Pause", key: "pause", onClick: async () => Pause());
                break;
            case Phase.YourTurn:
                view.Button([chip], "Show me", key: "show", onClick: async () => ShowMe());
                break;
            case Phase.Paused:
                view.Button([main], "Play", key: "play", onClick: async () => GoOn());
                break;
            case Phase.Done:
                view.Button([chip], "Again", key: "again", onClick: async () => Again());

                // Somebody who got the lesson from a link or a friend doesn't have it yet
                if (_lessonId.Value is { } id && _shelf.Value.All(k => k.Id != id))
                {
                    view.Button([chip], "Keep", key: "keep", onClick: () => KeepThisAsync(id));
                }

                view.Button([main], "New question", key: "new", onClick: async () => GoHome());
                return;
            default:
                return;
        }

        view.Button([chip], "I don't get it", key: "lost", onClick: async () => Ask("I don't get it. Explain it in another way."));
    }

    private const string Talk = "rounded-full bg-muted text-card-foreground hover:bg-border disabled:bg-muted disabled:text-card-foreground";

    private void Composer(UIView view, string placeholder, bool autoFocus) =>
        view.Composer(["default", "mx-auto w-full max-w-2xl rounded-3xl border-0 bg-card text-card-foreground shadow-lg"], key: "ask", placeholder: placeholder, ariaLabel: "Ask the teacher", sendLabel: "Ask", maxRows: 3, autoFocus: autoFocus,
            // The teacher is quiet as soon as somebody begins to talk
            onCaptureStart: async _ => Pause(),
            onSubmit: async words => Ask(words), onTalk: async words => Ask(words), talkModel: Ears,
            micStyle: ["default", Talk], sendButtonStyle: ["default", Talk]);
}
