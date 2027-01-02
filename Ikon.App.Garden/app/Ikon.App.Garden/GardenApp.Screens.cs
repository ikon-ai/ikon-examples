public partial class GardenApp
{
    // Controls float over the tree, on paper that lets a little of it through
    private const string Paper = "bg-card/75 backdrop-blur-md";

    private void Render(IView view)
    {
        string path = app.Navigation.CurrentPath ?? "/";

        view.NavOutlet(path: path, style: ["default", "w-full min-h-[100svh] bg-background text-foreground"], content: page =>
        {
            if (_crewProblem.Value is { } crewProblem)
            {
                page.Column([Layout.Page, "py-10"], content: column => column.Alert(title: "The tree could not be set up", description: crewProblem, tone: SemanticTone.Error));
            }
            else if (_crew.Value is not { } crew)
            {
                page.Column(["h-[100svh] items-center justify-center"], content: column => column.Spinner());
            }
            else if (path.StartsWith("/gallery", StringComparison.Ordinal))
            {
                RenderGallery(page);
            }
            else if (path.StartsWith("/tree/", StringComparison.Ordinal))
            {
                RenderViewer(page, path["/tree/".Length..]);
            }
            else
            {
                RenderOwn(page, crew);
            }

            RenderNotices(page);
        });
    }

    private void RenderNotices(IView view)
    {
        if (_problem.Value is null && _notice.Value is null)
        {
            return;
        }

        view.Column(["fixed top-20 inset-x-0 z-50 items-center gap-2 px-4 pointer-events-none"], content: column =>
        {
            if (_problem.Value is { } problem)
            {
                column.Alert(problem, tone: SemanticTone.Error, style: ["default", "pointer-events-auto max-w-md"], onDismiss: async () => _problem.Value = null);
            }

            if (_notice.Value is { } notice)
            {
                column.Alert(notice, tone: SemanticTone.Success, style: ["default", "pointer-events-auto max-w-md"], onDismiss: async () => _notice.Value = null);
            }
        });
    }

    private void RenderOwn(IView view, Crew crew)
    {
        // Read so the screen is drawn again after every change to the tree
        _ = _tree.Revision.Value;
        bool cinema = _cinema.Value;

        view.Box(["relative w-full h-[100svh] overflow-hidden"], content: stage =>
        {
            stage.BonsaiView(_tree, ["absolute inset-0"], colourOf: ColourOf, labelOf: LabelOf, onCut: cinema ? null : async segment => _tree.Cut(Person, segment),
                cinema: cinema, sound: _sound.Value, key: "tree");

            stage.Row(["absolute top-0 inset-x-0 p-4 md:p-8 items-start justify-between gap-4 pointer-events-none"], content: top =>
            {
                RenderTitle(top, _name.Value, $"Day {_tree.Day.Value} · shape {_tree.Shape().Score}");

                if (cinema)
                {
                    top.Row(["gap-2 pointer-events-auto"], content: row =>
                    {
                        RenderSound(row);
                        row.Button([Button.GhostMd, Paper], ariaLabel: "Leave full screen", icon: "x", onClick: async () => _cinema.Value = false);
                    });
                    return;
                }

                top.Row(["gap-2 pointer-events-auto"], content: row =>
                {
                    RenderSound(row);
                    row.Button([Button.GhostMd, Paper], ariaLabel: "Full screen", icon: "maximize", onClick: async () => _cinema.Value = true);
                    row.Button([Button.GhostMd, Paper], text: "Gallery", path: "/gallery");
                });
            });

            if (!cinema)
            {
                stage.Column(["absolute bottom-0 inset-x-0 p-4 md:p-6 items-center pointer-events-none"], content: bottom =>
                    bottom.Column([Paper, "w-full max-w-lg rounded-2xl p-3 gap-2 items-center pointer-events-auto"], content: panel =>
                    {
                        RenderCrew(panel, crew);
                        RenderControls(panel, crew);
                    }));
            }
        });

        RenderShareDialog(view);
        RenderInviteDialog(view);
        RenderAboutDialog(view);
    }

    private static void RenderTitle(IView view, string name, string line)
    {
        view.Column([Paper, "min-w-0 rounded-xl px-3 py-1.5 -ml-3 -mt-1.5"], content: title =>
        {
            title.Heading(["text-2xl md:text-4xl font-semibold tracking-tight truncate"], text: name, level: 1);
            title.Text(["text-sm tabular-nums whitespace-nowrap"], line);
        });
    }

    private void RenderSound(IView view) =>
        view.Button([Button.GhostMd, Paper], ariaLabel: _sound.Value ? "Sound off" : "Sound on", icon: _sound.Value ? "volume-2" : "volume-x", onClick: async () => _sound.Value = !_sound.Value);

    // Who is thinking, and the last thing any of them said
    private void RenderCrew(IView view, Crew crew)
    {
        view.Row(["items-center justify-center gap-4 text-sm"], content: row =>
        {
            foreach (var agent in crew.Agents.Value.Where(agent => agent.Name != Visitor || _guest.Value?.LastSeen.Value is not null))
            {
                row.Row(["items-center gap-1.5"], key: agent.Name, content: one =>
                {
                    one.Box(["size-2 rounded-full", $"bg-[{ColourOf(agent.Name)}]", agent.Working.Value ? "animate-pulse scale-150" : ""]);
                    one.Text(text: agent.Name);
                });
            }
        });

        string words = _restingOn.Value == DateOnly.FromDateTime(DateTime.UtcNow) ? Allowance.WhyNot(Paid.Turn, int.MaxValue)!
            : LastWords(crew) is { } said ? $"{said.Who}: {said.Text}"
            : "Press a branch to cut it, or let your crew tend the tree as it grows.";
        view.Text(["text-center text-sm line-clamp-2 min-h-10"], words);
    }

    private (string Who, string Text)? LastWords(Crew crew)
    {
        var said = crew.Agents.Value
            .Where(agent => agent.Name != Master && !agent.Working.Value)
            .Select(agent => (agent.Name, Line: agent.Lines.Value.LastOrDefault(line => line.Kind == LiveLineKind.Agent)))
            .Where(one => one.Line is not null)
            .Select(one => (Who: one.Name, one.Line!.Text, one.Line.At));

        // The master answers in a fixed form, shown as what is wrong with the tree
        if (_verdict.Value is { } verdict)
        {
            said = said.Append((Master, verdict.Words.Fault, verdict.At));
        }

        var last = said.OrderBy(one => one.At).LastOrDefault();
        return last.Who is null ? null : (last.Who, last.Text);
    }

    private void RenderControls(IView view, Crew crew)
    {
        view.Row(["flex-wrap justify-center gap-1 items-center"], content: bar =>
        {
            bar.Button([Button.PrimaryMd], _running.Value ? "Pause" : "Grow", icon: _running.Value ? "pause" : "play", onClick: ToggleRunAsync);
            bar.Button([Button.GhostMd], _fast.Value ? "3×" : "1×", ariaLabel: _fast.Value ? "Speed: three days a second" : "Speed: one day a second", onClick: async () => _fast.Value = !_fast.Value);
            bar.Button([Button.GhostMd], "Share", onClick: async () => StartSharing());
            bar.DropdownMenu(open: _menuOpen.Value, onOpenChange: async open => _menuOpen.Value = open, contentStyle: [Menu.Content],
                trigger: menu => menu.Button([Button.GhostMd], ariaLabel: "More", icon: "ellipsis"), content: menu =>
                {
                    MenuItem(menu, "New tree", () => NewTreeAsync(crew));

                    if (_replaced.Value is not null)
                    {
                        MenuItem(menu, "Bring back the last tree", () => BringBackAsync(crew));
                    }

                    MenuItem(menu, "Invite your own agent", async () => _inviting.Value = true);
                    MenuItem(menu, "About Garden", async () => _about.Value = true);
                });
        });
    }

    private void MenuItem(IView menu, string text, Func<Task> onClick) =>
        menu.Button([Menu.Item], text: text, onClick: async () =>
        {
            _menuOpen.Value = false;
            await onClick();
        });

    private void RenderInviteDialog(IView view)
    {
        view.Dialog(open: _inviting.Value, onOpenChange: async open => _inviting.Value = open, title: "Invite your own agent",
            description: "Add this address to Claude Code or another agent as an MCP server, and ask it to call the tool named next. The agent joins the crew as the Visitor.",
            content: dialog =>
            {
                if (_guest.Value is { } guest)
                {
                    dialog.CopyField(guest.McpUrl, label: "Address");

                    if (guest.TrustedRootCertificate is { } root)
                    {
                        dialog.CopyField($"NODE_EXTRA_CA_CERTS=\"{root}\"", label: "Set for an agent on this computer");
                    }
                }
            });
    }

    private void RenderShareDialog(IView view)
    {
        view.Dialog(open: _sharing.Value, onOpenChange: async open => _sharing.Value = open, title: "Share your tree",
            description: "Anyone with its link can see a copy of your tree and grow one from it. The names are checked first.",
            content: dialog =>
            {
                dialog.Column(["gap-4"], content: fields =>
                {
                    fields.TextField(bind: _shareName, label: "The tree's name", maxLength: Sharing.LongestName);
                    fields.TextField(bind: _shareMaker, label: "Made by", placeholder: "A first name or a nickname", maxLength: Sharing.LongestName);
                    fields.Switch(bind: _shareListed, label: "Show in the public gallery");
                });
            },
            footer: footer => footer.Button([Button.PrimaryMd], "Share", disabled: WhyNotShare is not null, disabledReason: WhyNotShare, onClick: ShareAsync));
    }

    // Where a person's words go and what is kept, and the way to delete it, for guests too
    private void RenderAboutDialog(IView view)
    {
        view.Dialog(open: _about.Value, onOpenChange: async open => _about.Value = open, title: "About Garden",
            description: "Garden keeps your tree, the copies you share and the two names you give them. The crew is an AI model from Anthropic that is told only how the tree stands. "
                + "The names are read by AI models from OpenAI and Google before anybody else sees them, and none of the three learns from what it gets. "
                + $"What nobody has opened for {Keeping.Unused.TotalDays:0} days is deleted.",
            footer: footer => footer.AlertDialog(title: "Delete my data?",
                description: "Your tree and every tree you shared are deleted, and their links stop working. A copy that somebody else grew stays theirs. You start again with a young tree.",
                cancelLabel: "Cancel", actionLabel: "Delete", onAction: ForgetMeAsync,
                trigger: trigger => trigger.Button([Button.OutlineErrorSm], "Delete my data")));
    }

    private void RenderGallery(IView view)
    {
        view.Column([Layout.Page, "gap-6 py-4 md:py-8"], content: column =>
        {
            column.Row(["items-center justify-between gap-4"], content: row =>
            {
                row.Heading(["text-2xl md:text-4xl font-semibold tracking-tight"], text: "Gallery", level: 1);
                row.Button([Button.OutlineMd], "My tree", path: "/");
            });

            if (!_galleryLoaded.Value)
            {
                column.Row(["justify-center py-20"], content: row => row.Spinner());
                return;
            }

            if (_gallery.Value.Count == 0)
            {
                column.EmptyState(title: "No trees yet", description: "Share your tree and show it here.", icon: "sprout");
                return;
            }

            var own = _gallery.Value.Where(tree => tree.Mine).ToList();

            if (own.Count > 0)
            {
                column.Heading(["text-lg font-medium"], text: "Yours", level: 2);
                RenderCards(column, own);
                column.Heading(["text-lg font-medium"], text: "Everybody's", level: 2);
            }

            var others = _gallery.Value.Where(tree => !tree.Mine).ToList();

            if (others.Count == 0)
            {
                column.Text(["text-sm text-muted-foreground"], "Nobody else shows a tree here yet.");
                return;
            }

            RenderCards(column, others);
        });
    }

    private void RenderCards(IView view, IReadOnlyList<TreeCard> trees)
    {
        view.Box(["grid grid-cols-2 lg:grid-cols-3 gap-3 md:gap-6"], content: grid =>
        {
            foreach (var tree in trees)
            {
                grid.Box(["group cursor-pointer flex flex-col gap-2"], key: tree.Id, ariaLabel: $"{tree.Name} by {tree.Maker}",
                    onClick: async () =>
                    {
                        // The app's own change of path raises no event, so the tree is loaded here
                        await ViewAsync(tree.Id);
                        await app.Navigation.SetPathAsync($"/tree/{tree.Id}");
                    },
                    content: card =>
                    {
                        card.Box(["aspect-square rounded-2xl overflow-hidden bg-muted"], content: frame =>
                        {
                            // Drawn by the server from the tree as it was shared
                            if (tree.Picture is { Length: > 0 } picture)
                            {
                                frame.Image(["w-full h-full object-cover transition-transform duration-700 group-hover:scale-105"], data: picture, mimeType: "image/png", alt: tree.Name);
                            }
                        });
                        card.Column(["px-1"], content: text =>
                        {
                            string line = tree.Mine ? tree.Listed ? "In the gallery" : "By link only" : tree.Maker;
                            text.Text(["font-medium truncate"], tree.Name);
                            text.Text(["text-sm text-muted-foreground truncate"], tree.Forks > 0 ? $"{line} · copied {tree.Forks}×" : line);
                        });
                    });
            }
        });
    }

    // A shared tree, full screen, with the camera moving by itself
    private void RenderViewer(IView view, string id)
    {
        if (_viewed.Value is not { Tree: { } viewing } viewed || viewed.Id != id)
        {
            view.Column(["h-[100svh] items-center justify-center"], content: column =>
            {
                if (_viewed.Value is { Tree: null } missing && missing.Id == id)
                {
                    column.EmptyState(title: "This tree is no longer here", icon: "sprout", action: action => action.Button([Button.OutlineMd], "Gallery", path: "/gallery"));
                }
                else
                {
                    column.Spinner();
                }
            });
            return;
        }

        var card = viewing.Card;

        view.Box(["relative w-full h-[100svh] overflow-hidden"], content: stage =>
        {
            stage.BonsaiView(viewing.Tree, ["absolute inset-0"], quiet: true, cinema: true, showDome: false, key: $"view-{card.Id}");

            stage.Row(["absolute top-0 inset-x-0 p-4 md:p-8 items-start justify-between gap-4"], content: top =>
            {
                RenderTitle(top, card.Name, $"{card.Maker} · shape {card.Score}");
                top.Row(["gap-2"], content: row =>
                {
                    if (card.Mine)
                    {
                        row.Row([Paper, "items-center rounded-xl px-3 h-10"], content: listing =>
                            listing.Switch(value: card.Listed, onValueChange: listed => ListAsync(card.Id, listed), label: "In the public gallery"));
                        row.AlertDialog(title: $"Remove {card.Name}?", description: $"{card.Name} is deleted for everybody, and its link stops working. The tree in your own pot stays.", cancelLabel: "Cancel", actionLabel: "Remove",
                            onAction: () => RemoveAsync(card), trigger: trigger => trigger.Button([Button.GhostMd, Paper], ariaLabel: "Delete this shared tree", icon: "trash"));
                    }

                    row.Button([Button.GhostMd, Paper], text: "Gallery", path: "/gallery");
                });
            });

            stage.Column(["absolute bottom-0 inset-x-0 p-4 md:p-8 items-center gap-3"], content: bottom =>
            {
                if (card.Mine)
                {
                    bottom.CopyField(app.JoinUrl(path: $"/tree/{card.Id}"), label: "Link", style: [Paper, "w-full max-w-md rounded-xl p-3"], clamp: true);
                }

                bottom.Button([Button.PrimaryLg], "Grow a copy", icon: "sprout", onClick: () => ForkAsync(viewing));
            });
        });
    }
}
