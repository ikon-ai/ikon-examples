public partial class ViaductApp
{
    private const int ProblemsShown = 4;

    private void Render(IView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden"], content: root =>
        {
            if (_shown.Value is not { } line)
            {
                return;
            }

            var working = _work.Value != null;
            root.ViaductView(_picture.Value, editable: !working, _riding.Value, _chosen.Value, _look.Value,
                onBend: BendAsync,
                onChoose: async index => _chosen.Value = _chosen.Value == index ? null : index,
                style: ["absolute inset-0"]);

            if (_riding.Value)
            {
                root.Button([Button.PrimaryMd, "absolute bottom-6 left-1/2 -translate-x-1/2"], text: "Get off", onClick: async () => _riding.Value = false);
                return;
            }

            RenderBends(root, line, working);

            root.Row(["absolute right-3 top-3 items-center gap-2"], content: top =>
            {
                if (_before.Count > 0 && !working)
                {
                    top.Button([Button.SecondaryMd, "bg-card hover:bg-muted"], icon: "undo-2", ariaLabel: "Undo", onClick: UndoAsync);
                }

                top.Button([Button.SecondaryMd, "bg-card hover:bg-muted"], icon: "train-front", text: "Ride", onClick: async () => _riding.Value = true);
            });

            root.Column(["absolute inset-x-0 bottom-0 gap-2 p-3 md:right-auto md:w-[25rem] md:p-5 max-lg:landscape:p-3"], content: side =>
            {
                if (_problem.Value is { } problem)
                {
                    side.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
                }

                side.Column(["gap-4 rounded-2xl bg-card p-5 shadow-lg max-md:gap-3 max-md:p-4 max-lg:landscape:gap-2.5 max-lg:landscape:p-4"], content: card => RenderCard(card, line));
            });

            RenderSources(root);
        });
    }

    private void RenderCard(IView card, Viaduct line)
    {
        card.Row(["items-baseline justify-between gap-3"], content: row =>
        {
            row.Heading(["text-xl font-semibold tracking-tight"], text: "Viaduct", level: 1);
            row.Text(["text-sm text-muted-foreground"], text: "Kalasatama to Viikki");
        });

        card.Grid(["grid-cols-3 gap-3"], content: facts =>
        {
            Fact(facts, $"€{line.Cost:0}m", $"of €{line.Budget:0}m", line.Cost > line.Budget);
            Fact(facts, string.Create(CultureInfo.InvariantCulture, $"{line.Homes:N0}"), "homes nearby", line.Homes < Rules.HomesWanted);
            Fact(facts, $"{line.Minutes:0} min", string.Create(CultureInfo.InvariantCulture, $"{line.Track.Length / 1000:0.0} km"), false);
        });

        if (_work.Value is { } work)
        {
            RenderWork(card, work);
            return;
        }

        if (_said.Value is { } said)
        {
            card.Text(["block text-sm leading-relaxed"], text: said);
        }

        if (line.Problems.Count > 0)
        {
            RenderProblems(card, line);
        }
        else if (_said.Value == null)
        {
            card.Text(["block text-sm leading-relaxed"], text: "The line can be built. Change something and see what breaks.");
        }

        card.Row(["flex-wrap gap-1.5 max-md:flex-nowrap max-md:overflow-x-auto max-lg:landscape:hidden"], content: row =>
        {
            foreach (var whatIf in WhatIf.All)
            {
                var on = line.Plan.WhatIfs.Contains(whatIf.Id);
                row.Toggle([Toggle.DefaultSm, "shrink-0 rounded-full border border-border px-3 text-sm data-[state=on]:border-primary data-[state=on]:bg-foreground data-[state=on]:text-background"], value: on, key: whatIf.Id, content: toggle => toggle.Text(text: whatIf.Title), onValueChange: _ => ChangeAsync(saved => saved.Toggle(whatIf.Id)));
            }
        });

        if (IsEnough)
        {
            card.Text(["block rounded-xl bg-muted p-3 text-sm leading-snug"], text: Allowance.Enough);
            return;
        }

        if (line.Problems.Count > 0)
        {
            card.Button([Button.PrimaryLg, "w-full"], text: "Let the engineer fix it", onClick: () => AskEngineerAsync("Make the line buildable: solve every problem."));
        }

        card.TextField([Input.Default, "h-11 border-0 bg-muted text-base shadow-none"],
            placeholder: "Ask the engineer: reach more homes",
            ariaLabel: "Ask the engineer",
            maxLength: Allowance.LongestRequest,
            clearOnSubmit: true,
            onSubmit: AskEngineerAsync);
    }

    private static void Fact(IView view, string value, string about, bool bad) => view.Column(["min-w-0 gap-0.5"], content: fact =>
    {
        fact.Text(["block text-2xl font-semibold tabular-nums tracking-tight max-md:text-xl", bad ? "text-destructive" : ""], text: value);
        fact.Text(["block text-xs text-muted-foreground"], text: about);
    });

    private void RenderProblems(IView card, Viaduct line)
    {
        card.Column(["gap-0.5 max-md:hidden max-lg:landscape:hidden"], content: list =>
        {
            foreach (var problem in line.Problems.Take(ProblemsShown))
            {
                if (problem.At is { } at)
                {
                    list.Button([Button.GhostSm, "-mx-3 h-auto justify-start whitespace-normal py-1.5 text-left text-sm font-normal"], icon: "map-pin", text: problem.Text, key: problem.Text, onClick: async () => LookAt(at));
                }
                else
                {
                    list.Text(["block py-1.5 text-sm"], text: problem.Text, key: problem.Text);
                }
            }

            if (line.Problems.Count > ProblemsShown)
            {
                list.Text(["block py-1 text-sm text-muted-foreground"], text: $"And {line.Problems.Count - ProblemsShown} more");
            }
        });

        card.Text(["hidden text-sm max-md:block max-lg:landscape:block"], text: line.Problems.Count == 1 ? line.Problems[0].Text : $"{line.Problems[0].Text}, and {line.Problems.Count - 1} more");
    }

    private void RenderWork(IView card, EngineerWork work)
    {
        card.Column(["gap-1.5"], content: notes =>
        {
            if (work.Notes.Count == 0)
            {
                notes.Text(["block animate-pulse text-sm"], text: "Reading the map");
            }

            foreach (var (note, i) in work.Notes.Select((note, i) => (note, i)).TakeLast(4))
            {
                var now = i == work.Notes.Count - 1;
                notes.Text(["block text-sm", now ? "animate-pulse" : "text-muted-foreground"], text: note, key: $"{i}");
            }
        });

        card.Button([Button.SecondaryMd, "w-full"], text: "Stop", onClick: async () => _working?.Cancel());
    }

    // The line is one picture, so this is how a keyboard, a screen reader or an agent bends it. It shows while it has the focus,
    // and a bend that was pressed in the picture shows its own buttons
    private void RenderBends(IView root, Viaduct line, bool working)
    {
        if (working)
        {
            return;
        }

        if (_chosen.Value is { } chosen && chosen < line.Plan.Bends.Count)
        {
            root.Row(["absolute left-1/2 top-3 -translate-x-1/2 max-md:top-16"], content: row =>
                row.Button([Button.OutlineErrorSm, "bg-card"], icon: "trash", text: "Remove this bend", onClick: () => RemoveBendAsync(chosen)));
        }

        root.Column(["sr-only focus-within:not-sr-only focus-within:absolute focus-within:left-3 focus-within:top-3 focus-within:z-20 focus-within:max-h-[90dvh] focus-within:overflow-y-auto focus-within:rounded-2xl focus-within:bg-card focus-within:p-3 focus-within:shadow-lg"], content: list =>
        {
            for (var i = 0; i < line.Plan.Bends.Count; i++)
            {
                var index = i;
                list.Row(["flex-wrap items-center gap-1"], key: $"bend{i}", content: row =>
                {
                    row.Text(["w-16 text-sm"], text: $"Bend {index + 1}");

                    foreach (var (way, icon, dx, dy) in new[] { ("north", "arrow-up", 0, 1), ("south", "arrow-down", 0, -1), ("west", "arrow-left", -1, 0), ("east", "arrow-right", 1, 0) })
                    {
                        row.Button([Button.GhostSm], icon: icon, ariaLabel: $"Move bend {index + 1} {way}", key: way, onClick: () => MoveBendAsync(index, dx * 40, dy * 40));
                    }

                    row.Button([Button.GhostSm], icon: "trash", ariaLabel: $"Remove bend {index + 1}", onClick: () => RemoveBendAsync(index));
                });
            }
        });
    }

    private async Task MoveBendAsync(int index, double east, double north)
    {
        if (index < Saved.Bends.Count)
        {
            await BendAsync(new BendData { Bends = [.. Saved.Bends.Select((b, i) => i == index ? new[] { b.X + east, b.Y + north } : [b.X, b.Y])], Done = true });
        }
    }

    private void RenderSources(IView root) => root.Dialog(
        title: "Where the city comes from",
        trigger: trigger => trigger.Button(["absolute bottom-1.5 right-3 text-[11px] text-muted-foreground max-md:bottom-auto max-md:left-3 max-md:right-auto max-md:top-3"], text: "© OpenStreetMap, City of Helsinki, GTK"),
        content: dialog => dialog.Column(["gap-2"], content: list =>
        {
            foreach (var source in _site.Data.Sources)
            {
                list.Text(["block text-sm"], text: source, key: source);
            }

            list.Text(["block pt-2 text-sm text-muted-foreground"], text: "Prices, homes and the rules are simplified. This app is a toy, and its numbers are not an estimate.");

            list.Column(["gap-1 border-t border-border pt-3"], content: yours =>
            {
                yours.Text(["block text-sm font-medium"], text: "Where your words and your line go");
                yours.Text(["block text-sm leading-relaxed text-muted-foreground"], text: "What you type to the engineer goes to OpenAI with your line. OpenAI keeps it for up to 30 days and doesn't train on it.");
                yours.Text(["block text-sm leading-relaxed text-muted-foreground"], text: $"Your line is kept so that you find it again, and deleted when you haven't come for {Keeper.Lifetime.Days} days. The engineer takes {Allowance.RequestsPerDay} requests a day. When you delete your data, today's count of requests stays until tomorrow.");
                yours.Button([Button.OutlineErrorSm, "mt-1 self-start"], text: "Delete my data", onClick: ForgetMeAsync);
            });
        }));
}
