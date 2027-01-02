public partial class IsletApp
{
    private static readonly string[] Ideas = ["a lighthouse", "a sleeping dragon", "a tiny bakery", "a pirate ship", "a wizard", "a hot air balloon", "a snail with a house on its back", "a stone circle that glows"];

    private readonly ClientReactive<int> _ideasFrom = new(0);

    private void Render(IView view)
    {
        if (_island.Value is not { } island)
        {
            return;
        }

        var things = Things.Select(thing => (Thing: thing, Painting: PaintingOf(thing))).Where(t => t.Painting != null).Select(t => (t.Thing, Painting: t.Painting!)).ToList();
        var chosen = things.FirstOrDefault(t => t.Thing.Id == _chosen.Value);

        view.Box(["relative h-dvh w-full overflow-hidden"], content: root =>
        {
            root.IsletView(island, things, _chosen.Value, _night.Value,
                onChoose: async id => Choose(id),
                onMove: (id, x, y) => MoveAsync(id, x, y),
                style: ["absolute inset-0"]);

            // The island is one picture, so this is how a keyboard, a screen reader or an agent chooses a thing. It shows
            // while it has the focus
            root.Column(["sr-only focus-within:not-sr-only focus-within:absolute focus-within:left-3 focus-within:top-3 focus-within:z-20 focus-within:max-h-[90dvh] focus-within:overflow-y-auto focus-within:rounded-2xl focus-within:bg-card focus-within:p-3 focus-within:shadow-lg"], content: list =>
            {
                list.Heading(text: "Islet", level: 1);

                foreach (var (thing, painting) in things)
                {
                    list.Button([Button.GhostSm], text: painting.Name, onClick: async () => Choose(thing.Id), key: thing.Id);
                }
            });

            root.Button([Button.GhostMd, "absolute right-3 top-3 text-white hover:bg-white/15 hover:text-white"],
                icon: _night.Value ? "sun" : "moon",
                ariaLabel: _night.Value ? "Make it day" : "Make it night",
                onClick: async () => _night.Value = !_night.Value);

            root.Button([Button.GhostMd, "absolute right-14 top-3 text-white hover:bg-white/15 hover:text-white"], icon: "info", ariaLabel: "About Islet", key: "about", onClick: async () => _isAbout.Value = true);
            RenderAbout(root);
            RenderDelete(root);

            root.Column(["pointer-events-none absolute inset-x-0 bottom-0 items-center gap-2 p-3 pb-5"], content: bottom =>
            {
                RenderNote(bottom);

                if (_easel.Value is { } easel)
                {
                    RenderEasel(bottom, easel);
                }
                else if (chosen.Thing != null)
                {
                    RenderThing(bottom, chosen.Thing, chosen.Painting);
                }
                else
                {
                    RenderAsk(bottom);
                }
            });
        });
    }

    private void Choose(string id)
    {
        _chosen.Value = id.Length == 0 || id == _chosen.Value ? null : id;
        _showsProgram.Value = false;
    }

    private void RenderNote(IView view)
    {
        if (_problem.Value is { } problem)
        {
            view.Box(["pointer-events-auto w-full max-w-xl"], content: v => v.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
        }
        else if (_before.Value != null && _easel.Value == null)
        {
            view.Button([Button.SecondarySm, "pointer-events-auto bg-card hover:bg-muted"], icon: "undo-2", text: "Undo", onClick: UndoAsync);
        }
    }

    private void RenderAbout(IView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md rounded-2xl"], title: "About Islet", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(["block"], "What you ask for goes to OpenAI, whose model writes the program that paints it. OpenAI keeps it for up to 30 days and doesn't train on it.");
                view.Text(["block"], $"Islet keeps the programs on your island and where they stand, and only you see them. An island that nobody visits for {Lifetime.Days} days is deleted.");
                view.Text(["block"], $"The painter makes up to {Allowance.MostTries} tries a day for you. A painting takes one, or up to three when a program fails.");
                view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data", key: "forget", onClick: async () => (_isAbout.Value, _isDeleting.Value) = (false, true));
            }));

    private void RenderDelete(IView view) =>
        view.AlertDialog(contentStyle: ["default", "max-w-md rounded-2xl"], title: "Delete your data?", description: "Everything you had painted is deleted, and your island is as it was at the start. What the painter has done for you today still counts.",
            open: _isDeleting.Value, onOpenChange: async open => _isDeleting.Value = open, cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync);

    private void RenderAsk(IView view)
    {
        view.Row(["pointer-events-auto max-w-xl flex-wrap justify-center gap-2 max-md:landscape:hidden"], content: row =>
        {
            for (var i = 0; i < 3; i++)
            {
                var idea = Ideas[(_ideasFrom.Value + i) % Ideas.Length];
                row.Button([Button.SecondarySm, "bg-card hover:bg-muted", i == 2 ? "max-sm:hidden" : ""], text: idea, key: idea, onClick: async () =>
                {
                    _ideasFrom.Value += 3;
                    Paint(idea);
                });
            }
        });

        view.Box(["pointer-events-auto w-full max-w-xl rounded-2xl bg-card p-2 shadow-lg"], content: box =>
            box.TextField([Input.Default, "h-12 border-0 bg-transparent text-base shadow-none"],
                placeholder: "What should live here?",
                ariaLabel: "What should live here?",
                maxLength: Allowance.LongestWords,
                clearOnSubmit: true,
                onSubmit: async words => Paint(words)));
    }

    /// <summary>The picture and its program, both growing while the painter writes.</summary>
    private void RenderEasel(IView view, Easel easel)
    {
        view.Box(["pointer-events-auto flex h-56 w-full gap-4 overflow-hidden rounded-2xl bg-card p-4 shadow-lg md:h-[min(44rem,calc(100dvh-6rem))] md:w-80 md:flex-col md:self-end lg:w-96"], content: row =>
        {
            row.Box(["h-full w-36 shrink-0 rounded-xl bg-muted p-3 md:h-64 md:w-full"], content: box =>
            {
                if (easel.SoFar is { } painting)
                {
                    box.PaintingView(painting, ["h-full w-full"]);
                }
            });

            row.Column(["min-h-0 min-w-0 flex-1 gap-2"], content: column =>
            {
                column.Row(["items-center justify-between gap-2"], content: top =>
                {
                    top.Text(["line-clamp-2 min-w-0 text-base font-semibold md:text-lg"], text: easel.Words);
                    top.Button([Button.GhostSm, "shrink-0"], text: "Stop", onClick: async () => _painting?.Cancel());
                });

                // The newest line is at the bottom, and older ones leave at the top
                column.Box(["relative min-h-0 flex-1 overflow-hidden"], content: code =>
                    code.Text(["absolute inset-x-0 bottom-0 whitespace-pre-wrap break-words font-mono text-[11px] leading-[16px] text-muted-foreground"],
                        text: easel.Program.Length > 0 ? easel.Program[^Math.Min(easel.Program.Length, 1800)..] : "Planning the painting"));
            });
        });
    }

    private void RenderThing(IView view, Thing thing, Painting painting)
    {
        view.Column(["pointer-events-auto w-full gap-3 rounded-2xl bg-card p-4 shadow-lg md:w-80 md:self-end lg:w-96"], key: thing.Id, content: card =>
        {
            card.Row(["items-center gap-4"], content: top =>
            {
                top.Box(["size-24 shrink-0 max-sm:size-20 rounded-xl bg-muted p-2"], content: box => box.PaintingView(painting, ["h-full w-full"], _downloads.Value));

                top.Column(["min-w-0 flex-1 gap-2"], content: words =>
                {
                    words.Row(["items-center justify-between gap-2"], content: line =>
                    {
                        line.Heading(["min-w-0 truncate text-lg font-semibold"], text: painting.Name, level: 2);
                        line.Button([Button.GhostSm, "shrink-0"], icon: "x", ariaLabel: "Close", onClick: async () => _chosen.Value = null);
                    });

                    words.Row(["flex-wrap gap-1"], content: row =>
                    {
                        row.Button([Button.SecondarySm], text: "Program", onClick: async () => _showsProgram.Value = !_showsProgram.Value);
                        row.Button([Button.SecondarySm], icon: "download", ariaLabel: "Download as a sprite sheet", onClick: async () => _downloads.Value++);
                        row.Button([Button.SecondarySm], icon: "trash", ariaLabel: $"Remove {painting.Name}", onClick: () => RemoveAsync(thing.Id));
                    });
                });
            });

            if (_showsProgram.Value)
            {
                card.ScrollArea(rootStyle: ["h-56 rounded-xl bg-muted md:h-96"], content: scroll =>
                    scroll.Box(["p-3"], content: page =>
                        page.Text(["block whitespace-pre-wrap break-words font-mono text-[11px] leading-[16px]"], text: thing.Program)));
            }

            card.TextField([Input.Default, "h-11 border-0 bg-muted text-base shadow-none"],
                placeholder: "Say what to change: make it older, add a cat",
                ariaLabel: "What to change",
                maxLength: Allowance.LongestWords,
                clearOnSubmit: true,
                onSubmit: async words => Paint(words, thing.Id));
        });
    }
}
