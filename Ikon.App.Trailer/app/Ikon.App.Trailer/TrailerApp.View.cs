public partial class TrailerApp
{
    private static readonly string[] Ideas = ["My cat has to go to the vet", "The office printer is out of paper", "Grandpa learns to use a smartphone"];

    private void Render(UIView view)
    {
        view.ScrollArea(rootStyle: ["h-dvh bg-background"], content: view =>
        {
            view.Column(["mx-auto min-h-dvh w-full max-w-6xl gap-5 px-4 py-4 md:px-8 md:py-6"], content: view =>
            {
                view.Row(["items-center justify-between"], content: view =>
                {
                    view.Heading(["text-lg font-semibold tracking-tight"], text: "Trailer", level: 1);

                    view.Row(["items-center gap-2"], content: view =>
                    {
                        if (_film.Value is { } film && _work.Value == null && IsMine(film))
                        {
                            Actions(view, film);
                        }

                        view.Button([Button.GhostSm], "About", onClick: async () => _isAbout.Value = true);
                    });
                });

                view.Box(["relative mx-auto aspect-video w-full max-w-[calc((100dvh-15rem)*16/9)] max-md:max-w-none overflow-hidden rounded-xl bg-black max-md:-mx-4 max-md:w-[calc(100%+2rem)] max-md:rounded-none"], key: "screen", content: Screen);

                view.AIDisclosure(AIDisclosureKind.GeneratedContent, text: "Made with AI. The people and places in these trailers are invented.");

                if (_problem.Value is { } problem)
                {
                    view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
                }

                if (_notice.Value is { } notice)
                {
                    view.Alert(notice, tone: SemanticTone.Info, onDismiss: async () => _notice.Value = null);
                }

                Asking(view);
                Row(view, "Yours", Mine);
                Row(view, "Watch", [.. _samples.Value.Select(s => new Poster(s.Id, s.Script.Title, s.Script.Letters, s.Shots[0].Picture!.Url))]);
            });
        });

        About(view);
    }

    // Where a person's words go and what is kept, and the way to delete it, one press from the first screen
    private void About(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-lg"], title: "About Trailer", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-4 text-sm"], content: view =>
            {
                view.Text(["block"], "What you type goes to OpenAI, which writes the script, and this app doesn't keep it. Google draws, speaks and films that script. ElevenLabs makes the music and gets none of your words. Nobody trains AI on it.");
                view.Text(["block"], "Your trailers are kept until you delete them, or until nobody has opened them for 90 days. Anybody with a link can watch a trailer that has passed the safety check.");
                view.Text(["block text-muted-foreground"], $"A day has room for about three new trailers and the filming of {Allowance.Most(Part.Clip)} shots.");
                view.AlertDialog(title: "Delete your data?", description: "This deletes all your trailers with their pictures, sound and video, and their links stop working. A copy that a browser or a network has saved can stay for up to two days.",
                    cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync, key: "erase",
                    trigger: view => view.Button([Button.SecondarySm, "self-start"], "Delete my data", disabled: _work.Value != null));
            }));

    private void Screen(UIView view)
    {
        if (_work.Value is { } work && work.Step is not ("Filming" or "Checking"))
        {
            Making(view, work);
        }
        else if (_film.Value is { } film)
        {
            view.TrailerScreen(TrailerNodes.ToScreen(film), _play.Value, ["absolute inset-0"], key: film.Id);
        }
    }

    // The shots come up as they are drawn, each with what will be said over it
    private static void Making(UIView view, Work work)
    {
        if (work.Telling is { } telling)
        {
            view.Column(["absolute inset-0 items-center justify-center gap-4 p-6 pb-16 text-center"], key: "telling", content: view =>
            {
                view.Text(["block max-w-3xl text-balance text-3xl font-semibold tracking-tight max-md:text-xl"], telling.Title);

                foreach (var line in telling.Lines.TakeLast(3))
                {
                    view.Text(["block text-base text-muted-foreground max-md:text-sm motion-[0:opacity-0,100:opacity-100] motion-duration-500ms"], line, key: line);
                }
            });
            Step(view, work.Step);
            return;
        }

        view.Box(["absolute inset-0 grid grid-cols-3 gap-1 p-1"], key: "making", content: view =>
        {
            for (var i = 0; i < 6; i++)
            {
                var shot = work.Film?.Shots.ElementAtOrDefault(i);
                view.Box(["relative overflow-hidden rounded-sm bg-card"], key: $"shot-{i}", content: view =>
                {
                    if (shot?.Picture is { } picture)
                    {
                        view.Image(["absolute inset-0 size-full object-cover motion-[0:opacity-0,100:opacity-100] motion-duration-700ms"], src: picture.Url, alt: shot.Scene.Picture);
                    }
                    else if (shot != null)
                    {
                        view.Text(["absolute inset-0 flex items-center justify-center p-3 text-center text-sm text-muted-foreground max-md:text-xs"], shot.Scene.Line.Length > 0 ? shot.Scene.Line : shot.Scene.Card);
                    }
                });
            }
        });
        Step(view, $"{work.Film?.Script.Title}: {work.Step.ToLowerInvariant()}");
    }

    private static void Step(UIView view, string step) =>
        view.Row(["absolute bottom-3 left-3 items-center gap-2 rounded-full bg-background/85 px-4 py-2"], key: "step", content: view =>
        {
            view.Spinner(["size-4"]);
            view.Text(["text-sm font-medium"], step);
        });

    private void Actions(UIView view, Film film)
    {
        view.Row(["items-center gap-2"], content: view =>
        {
            if (film.Unfilmed > 0)
            {
                view.Button([Button.PrimarySm], "Film it", onClick: async () => FilmIt());
            }

            // A link works for others only after the check, so there is nothing to share before it
            if (film.IsChecked)
            {
                view.ActionButton([Button.SecondarySm], text: "Share", options: new ShareActionOptions { Title = film.Script.Title, Text = $"{film.Script.Tagline} (made with AI)", Url = app.JoinUrl(new { film = film.Id }) });
            }
            else
            {
                view.Button([Button.SecondarySm], "Check to share", onClick: async () => CheckIt());
            }

            view.AlertDialog(title: $"Delete {film.Script.Title}?", description: "This deletes the trailer with its pictures, sound and video, and its link stops working.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                onAction: async () => await DeleteAsync(film), trigger: view => view.Button([Button.GhostSm], icon: "trash-2", ariaLabel: "Delete this trailer"));
        });
    }

    private void Asking(UIView view)
    {
        var busy = _work.Value is { } work;
        var mine = _film.Value is { } film && IsMine(film) ? _film.Value : null;

        view.Column(["gap-3"], key: "asking", content: view =>
        {
            view.Row(["flex-wrap gap-2"], content: view =>
            {
                view.TextField(["default", "h-12 min-w-64 flex-1 text-base max-md:basis-full"], placeholder: "What is the film about?", ariaLabel: "What is the film about?", bind: _words, maxLength: 400, disabled: busy, onSubmit: async _ => Ask(null));
                view.Button([Button.PrimaryLg], "Make it", disabled: busy || _words.Value.Trim().Length == 0, onClick: async () => Ask(null));

                if (mine != null)
                {
                    view.Button([Button.SecondaryLg], "Change this one", disabled: busy || _words.Value.Trim().Length == 0, onClick: async () => Ask(mine));
                }
            });

            if (_work.Value is { Step: "Filming", Film: { } filming })
            {
                view.Row(["items-center gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Spinner(["size-4"]);
                    view.Text([], $"Filming {filming.Script.Title}: {filming.Shots.Count - filming.Unfilmed} of {filming.Shots.Count} shots. This takes a few minutes.");
                });
            }
            else if (_work.Value is { Step: "Checking", Film: { } checking })
            {
                view.Row(["items-center gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Spinner(["size-4"]);
                    view.Text([], $"Checking {checking.Script.Title} before it can be shared.");
                });
            }
            else if (!busy && Mine.Count == 0)
            {
                view.Row(["flex-wrap gap-2"], content: view =>
                {
                    foreach (var idea in Ideas)
                    {
                        view.Button([Button.SecondarySm, "rounded-full"], idea, key: idea, onClick: async () => Make(idea, null));
                    }
                });
            }
        });
    }

    private void Ask(Film? change)
    {
        Make(_words.Value, change);
        _words.Value = "";
    }

    private void Row(UIView view, string name, IReadOnlyList<Poster> posters)
    {
        if (posters.Count == 0)
        {
            return;
        }

        view.Column(["gap-2"], key: name, content: view =>
        {
            view.Heading(["text-sm font-medium text-muted-foreground"], text: name, level: 2);
            view.Box(["grid grid-cols-2 gap-3 md:grid-cols-4"], content: view =>
            {
                foreach (var poster in posters)
                {
                    view.Button(["relative aspect-video overflow-hidden rounded-lg bg-card p-0 outline-none focus-visible:ring-2 focus-visible:ring-brand disabled:opacity-50 disabled:pointer-events-none", _film.Value?.Id == poster.Id ? "ring-2 ring-foreground" : ""],
                        key: poster.Id, ariaLabel: $"Play {poster.Title}", disabled: _work.Value is { Step: not ("Filming" or "Checking") }, onClick: async () => await PickAsync(poster.Id), content: view =>
                        {
                            view.Image(["absolute inset-0 size-full object-cover"], src: poster.Picture, alt: "");
                            view.Text(["absolute inset-x-0 bottom-0 block bg-gradient-to-t from-black/80 to-transparent p-3 pt-10 text-left text-sm font-semibold text-white"], poster.Title);
                        });
                }
            });
        });
    }
}
