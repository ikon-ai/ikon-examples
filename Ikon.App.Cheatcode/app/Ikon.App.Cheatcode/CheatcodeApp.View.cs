public partial class CheatcodeApp
{
    private static readonly string[] Wishes = ["Freeze the sea", "Give me a jetpack", "Make me tiny", "Put the giant to sleep"];

    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden"], content: view =>
        {
            view.CheatGame(_cheats.Value, _round.Value, _busy.Value, OnStarAsync, OnBrokenAsync);

            view.Row(["absolute inset-x-0 top-0 items-start justify-between gap-3 p-4 pointer-events-none"], key: "top", content: view =>
            {
                view.Column(["gap-15"], content: view =>
                {
                    view.Heading(["text-xl font-extrabold leading-none tracking-tight"], text: "Cheatcode", level: 1);

                    if (_cheats.Value.Count == 0 && !_busy.Value)
                    {
                        view.Text(["block max-w-56 text-lg font-bold leading-tight"], key: "goal", text: "Only one star can be reached fairly.");
                    }
                });
                Actions(view);
            });

            view.Column(["absolute inset-x-0 bottom-0 mx-auto w-full max-w-lg gap-2 px-3 pb-3 landscape:max-lg:max-w-sm pointer-events-none"], key: "panel", content: Panel);

            view.Column(["absolute inset-x-3 top-26 mx-auto max-w-md gap-2 landscape:max-lg:top-3"], key: "notices", content: view =>
            {
                if (_problem.Value is { } problem)
                {
                    view.Alert(problem, key: "problem", tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
                }

                if (_note.Value is { } note)
                {
                    view.Alert(note, key: "note", tone: SemanticTone.Info, onDismiss: async () => _note.Value = null);
                }
            });

            if (_won.Value)
            {
                Won(view);
            }

            view.Dialog(contentStyle: ["default", "max-w-md"], title: "Share this world",
                description: $"Whoever opens the link plays with the cheats that are on. They get the names and the code of the cheats, and nothing you typed or said. AI models check your world before you get a link. A link stops working after {Keeper.Lifetime.Days} days without a visit.",
                open: _isSharing.Value, onOpenChange: async open => _isSharing.Value = open, content: ShareBox);

            view.Dialog(contentStyle: ["default", "max-w-md"], title: "About Cheatcode", description: About, open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
                view.Row(["flex-wrap gap-2"], content: view =>
                {
                    StopSharing(view);
                    view.AlertDialog(title: "Delete your data?", description: "Your cheats and the links to them are deleted. The links stop working at once.", cancelLabel: "Cancel", actionLabel: "Delete",
                        onAction: ForgetMeAsync, trigger: view => view.Button([Button.OutlineErrorSm], "Delete my data"));
                }));
        });
    }

    private void StopSharing(UIView view)
    {
        if (_hasLinks.Value)
        {
            view.AlertDialog(title: "Stop sharing?", description: "Every link you made stops working. Your own cheats stay.", cancelLabel: "Cancel", actionLabel: "Stop sharing",
                onAction: StopSharingAsync, trigger: view => view.Button([Button.OutlineErrorSm], "Stop sharing"));
        }
    }

    private void ShareBox(UIView view) =>
        view.Column(["gap-3"], content: view =>
        {
            if (_link.Value is { } link)
            {
                view.CopyField(link, label: "Link");
            }
            else
            {
                view.Button([Button.PrimaryMd], _isChecking.Value ? "Checking" : "Make a link", disabled: _isChecking.Value, onClick: ShareAsync);
            }

            StopSharing(view);
        });

    private void Actions(UIView view) =>
        view.Row(["items-center gap-2 pointer-events-auto"], content: view =>
        {
            if (_visiting.Value)
            {
                view.Button([Button.SecondarySm], "My world", onClick: GoHomeAsync);
            }

            if (_cheats.Value.Any(c => c.On))
            {
                view.Button([Button.SecondarySm], "Share", onClick: OpenSharingAsync);
            }

            view.AlertDialog(title: "Start over?", description: "This removes every cheat and puts the stars back where they were.", cancelLabel: "Cancel", actionLabel: "Start over",
                onAction: StartOverAsync, trigger: view => view.Button([Button.SecondarySm], icon: "rotate-ccw", ariaLabel: "Start over"));

            view.Button([Button.SecondarySm], icon: "info", ariaLabel: "About Cheatcode", onClick: async () => _isAbout.Value = true);
        });

    private void Panel(UIView view)
    {
        view.Row(["-mx-3 items-center gap-1.5 overflow-x-auto px-3 [scrollbar-width:none] pointer-events-auto"], key: "chips", props: new Dictionary<string, object> { ["data-scroll-fade"] = "clear" }, content: view =>
        {
            if (_busy.Value)
            {
                view.Row(["h-9 shrink-0 items-center gap-2 rounded-full bg-foreground px-4 text-sm font-semibold text-background"], key: "busy", content: view =>
                {
                    view.Spinner(["size-4"]);
                    view.Text([], "Cheating");
                });
            }

            if (_cheats.Value.Count == 0 && !_busy.Value)
            {
                foreach (var wish in Wishes)
                {
                    view.Button([Button.SecondarySm, "h-9 shrink-0 rounded-full"], wish, key: wish, onClick: async () => Wish(wish));
                }
            }

            foreach (var cheat in _cheats.Value.Reverse())
            {
                view.Button([cheat.On ? Button.PrimarySm : Button.SecondarySm, "h-9 shrink-0 rounded-full", cheat.On ? "" : "line-through opacity-80"], cheat.Name, key: cheat.Id,
                    ariaLabel: cheat.On ? $"Switch off {cheat.Name}" : $"Switch on {cheat.Name}", onClick: async () => await SwitchAsync(cheat, on: !cheat.On));
            }
        });

        view.Composer(["default", "rounded-2xl border-2 border-foreground bg-card pointer-events-auto"], key: "wish", placeholder: "Type any cheat", ariaLabel: "Type any cheat", busy: _busy.Value, maxRows: 3, spaceToTalk: false,
            onSubmit: async words => Wish(words), onTalk: _canTalk.Value ? SaidAsync : null);
    }

    private async Task OnStarAsync(int stars) => _won.Value = stars >= Cheats.Stars;

    private void Won(UIView view)
    {
        var cheats = _cheats.Value.Count(c => c.On);

        view.Column(["absolute inset-x-4 top-1/4 mx-auto max-w-sm items-center gap-4 rounded-3xl border-2 border-foreground bg-background p-6 text-center motion-[0:opacity-0_scale-90,100:opacity-100_scale-100] motion-duration-300ms"], key: "won", content: view =>
        {
            view.Heading(["text-3xl font-extrabold leading-none tracking-tight"], text: "All six stars", level: 2);
            view.Text(["block text-lg"], cheats switch { 0 => "And no cheats on. How?", 1 => "With a single cheat.", _ => $"With {cheats} cheats. Shameless." });
            view.Row(["flex-wrap justify-center gap-2"], content: view =>
            {
                view.Button([Button.PrimaryMd], "Share", onClick: OpenSharingAsync);
                view.Button([Button.SecondaryMd], "Start over", onClick: StartOverAsync);
                view.Button([Button.GhostMd], "Keep playing", onClick: async () => _won.Value = false);
            });
        });
    }
}
