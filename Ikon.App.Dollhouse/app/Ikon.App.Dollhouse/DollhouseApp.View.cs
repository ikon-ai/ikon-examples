public partial class DollhouseApp
{
    private static readonly string[] Paints = ["#F2EDE4", "#D8B98F", "#C98B5B", "#A8483A", "#D9A5A0", "#E0B04C", "#8FA58A", "#4F6B5C", "#8FAEC0", "#3E5673", "#6B4A5E", "#3A3735"];

    private static readonly string[] Ideas = ["A beekeeper and her three cats", "Two students with no money and good taste", "Grandparents who host everyone on Sundays"];

    private readonly ClientReactive<string> _group = new(Catalog.All[0].Group);
    private readonly ClientReactive<bool> _adding = new(false);
    private readonly ClientReactive<bool> _album = new(false);

    private void Render(IView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden"], content: root =>
        {
            if (_shown.Value is not { } house)
            {
                return;
            }

            var working = _work.Value != null;
            root.DollhouseView(_picture.Value, _room.Value, _chosen.Value, editable: !working && _room.Value != null, _moves.Value, _shoot.Value,
                onMove: async move =>
                {
                    _moves.Value++;
                    Move(move.Id, move.X, move.Y);
                },
                onChoose: async choice => Choose(choice),
                onView: DevelopAsync,
                style: ["absolute inset-0"]);

            RenderTop(root, house, working);

            root.Column(["absolute inset-x-0 bottom-0 gap-2 p-3 md:right-auto md:w-[24rem] md:p-5 max-lg:landscape:w-[21rem] max-lg:landscape:p-3"], content: side =>
            {
                if (_problem.Value is { } problem)
                {
                    side.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
                }

                side.Column(["gap-3.5 rounded-3xl bg-card p-5 shadow-lg max-md:gap-3 max-md:p-4 max-lg:landscape:p-4"], content: card =>
                {
                    if (_room.Value is { } room)
                    {
                        RenderRoom(card, house, room, working);
                    }
                    else
                    {
                        RenderHouse(card, house, working);
                    }
                });
            });

            if (_room.Value is { } index && !working)
            {
                RenderPieces(root, index);
                RenderChosen(root, index);
            }

            RenderAdd(root);
            RenderPhotos(root);
            RenderAbout(root);
        });
    }

    private void Choose(ChooseData choice)
    {
        if (_room.Value == null)
        {
            Go(Math.Clamp(choice.Room, 0, House.RoomCount - 1));
            return;
        }

        _chosen.Value = choice.Id == _chosen.Value ? null : choice.Id;
    }

    private void RenderTop(IView root, House house, bool working) => root.Row(["absolute right-3 top-3 items-center gap-2 md:right-5 md:top-5"], content: top =>
    {
        if (_before.Count > 0 && !working)
        {
            top.Button([Button.SecondaryMd, "rounded-full bg-card hover:bg-muted"], icon: "undo-2", ariaLabel: "Undo", onClick: async () => Undo());
        }

        if (!working)
        {
            top.Button([Button.SecondaryMd, "rounded-full bg-card hover:bg-muted"], icon: house.Evening ? "sun" : "moon", ariaLabel: house.Evening ? "Switch to day" : "Switch to evening", onClick: async () => Change(Saved with { Evening = !Saved.Evening }));
        }

        if (_photos.ValueFor(UserId).Count > 0)
        {
            top.Button([Button.SecondaryMd, "rounded-full bg-card hover:bg-muted"], icon: "images", ariaLabel: "Photos", onClick: async () => _album.Value = true);
        }

        top.Button([Button.SecondaryMd, "rounded-full bg-card hover:bg-muted"], icon: "info", ariaLabel: "About", onClick: async () => _about.Value = true);
    });

    private void RenderHouse(IView card, House house, bool working)
    {
        card.Heading(["text-2xl font-semibold tracking-tight max-md:text-xl"], text: "Dollhouse", level: 1);

        if (working)
        {
            RenderWork(card, house);
            return;
        }

        card.TextField([Input.Default, "h-12 rounded-full border-0 bg-muted px-4 text-base shadow-none"], placeholder: "Who lives here?", ariaLabel: "Who lives here?", maxLength: 300, clearOnSubmit: true, onSubmit: async words => Ask(words, null));

        card.Column(["items-start max-md:hidden max-lg:landscape:hidden"], content: ideas =>
        {
            foreach (var idea in Ideas)
            {
                ideas.Button([Button.GhostSm, "-mx-3 h-auto whitespace-normal py-1.5 text-left text-sm font-normal text-muted-foreground"], text: idea, key: idea, onClick: async () => Ask(idea, null));
            }
        });

        card.Grid(["grid-cols-2 gap-2"], content: rooms =>
        {
            for (var i = 0; i < house.Rooms.Count; i++)
            {
                var index = i;
                rooms.Button([Button.SecondaryMd, "w-full justify-start truncate rounded-xl bg-muted px-3 text-sm font-medium hover:bg-border"], text: house.Rooms[i].Name, key: $"room{i}", onClick: async () => Go(index));
            }
        });
    }

    private void RenderRoom(IView card, House house, int index, bool working)
    {
        card.Row(["items-center gap-1"], content: row =>
        {
            row.Button([Button.GhostSm, "-ml-2"], icon: "arrow-left", ariaLabel: "The whole house", onClick: async () => Go(null));
            row.Heading(["truncate text-xl font-semibold tracking-tight"], text: house.Rooms[index].Name, level: 1);
        });

        if (working)
        {
            RenderWork(card, house);
            return;
        }

        if (_layouts[index].Problems is { Count: > 0 } problems)
        {
            card.Row(["items-center justify-between gap-3"], content: row =>
            {
                row.Text(["text-sm text-destructive"], text: problems.Count == 1 ? problems[0].Text : $"{problems[0].Text}, and {problems.Count - 1} more");
                row.Button([Button.SecondarySm, "shrink-0 rounded-full"], text: "Tidy up", onClick: async () => Tidy(index));
            });
        }

        card.TextField([Input.Default, "h-12 rounded-full border-0 bg-muted px-4 text-base shadow-none"], placeholder: "Make it cosier", ariaLabel: "What to change", maxLength: 300, clearOnSubmit: true, onSubmit: async words => Ask(words, index));

        card.Row(["gap-2"], content: row =>
        {
            row.Button([Button.SecondaryLg, "flex-1 rounded-full bg-muted hover:bg-border"], icon: "plus", text: "Add", onClick: async () => _adding.Value = true);
            row.Button([Button.PrimaryLg, "flex-1 rounded-full"], icon: "camera", text: _developing.Value ? "Developing" : "Photo", disabled: _developing.Value, onClick: async () => TakePhoto());
        });
    }

    private void RenderWork(IView card, House house)
    {
        card.Column(["gap-1.5"], content: notes =>
        {
            if (_work.Value is not { Notes.Count: > 0 } work)
            {
                notes.Text(["block animate-pulse text-sm"], text: _room.Value == null ? "Planning the rooms" : "Looking around");
                return;
            }

            foreach (var (index, note) in work.Notes)
            {
                notes.Row(["gap-2 text-sm"], key: $"note{index}", content: row =>
                {
                    row.Text(["shrink-0 font-medium"], text: house.Rooms[index].Name);
                    row.Text(["animate-pulse truncate text-muted-foreground"], text: note);
                });
            }
        });

        card.Button([Button.SecondaryMd, "w-full rounded-full"], text: "Stop", onClick: async () => _working?.Cancel());
    }

    private void RenderChosen(IView root, int index)
    {
        if (_chosen.Value is not { } id || _layouts[index].Pieces.FirstOrDefault(p => p.Piece.Id == id) is not { } chosen)
        {
            return;
        }

        root.Column(["absolute left-1/2 top-3 max-w-[calc(100vw-1.5rem)] -translate-x-1/2 gap-2 rounded-3xl bg-card p-3 shadow-lg max-md:top-16 max-md:w-72 md:top-5"], content: bar =>
        {
            bar.Row(["items-center justify-between gap-1"], content: row =>
            {
                row.Text(["truncate pl-1.5 text-sm font-medium first-letter:uppercase"], text: chosen.Item.Name);
                row.Row(["gap-1"], content: tools =>
                {
                    if (chosen.Item.Place != Place.Wall)
                    {
                        tools.Button([Button.GhostSm], icon: "rotate-cw", ariaLabel: "Turn", onClick: async () => Move(id, chosen.Piece.X, chosen.Piece.Y, chosen.Piece.Turn + 45));
                    }

                    tools.Button([Button.OutlineErrorSm, "border-0"], icon: "trash", ariaLabel: $"Remove the {chosen.Item.Name}", onClick: async () => Remove(id));
                    tools.Button([Button.GhostSm], icon: "x", ariaLabel: "Done", onClick: async () => _chosen.Value = null);
                });
            });

            bar.Row(["flex-wrap gap-1.5 px-1 pb-1 max-md:grid max-md:grid-cols-6"], content: paints =>
            {
                foreach (var paint in Paints)
                {
                    paints.Button([$"size-7 rounded-full border border-border bg-[{paint}] max-md:size-9", chosen.Piece.Color == paint ? "ring-2 ring-foreground ring-offset-2" : ""], ariaLabel: $"Colour {paint}", key: paint, onClick: async () => Paint(id, chosen.Piece.Color == paint ? null : paint));
                }
            });
        });
    }

    // The room is one picture, so this is how a keyboard, a screen reader or an agent reaches a piece. It shows while it has the focus
    private void RenderPieces(IView root, int index) => root.Column(["sr-only focus-within:not-sr-only focus-within:absolute focus-within:left-3 focus-within:top-3 focus-within:z-20 focus-within:max-h-[60dvh] focus-within:w-72 focus-within:overflow-y-auto focus-within:rounded-3xl focus-within:bg-card focus-within:p-3 focus-within:shadow-lg"], content: list =>
    {
        foreach (var placed in _layouts[index].Pieces)
        {
            var piece = placed.Piece;
            list.Button([Button.GhostSm, "w-full justify-start"], text: placed.Item.Name, key: piece.Id, onClick: async () => _chosen.Value = piece.Id);

            if (piece.Id != _chosen.Value)
            {
                continue;
            }

            list.Row(["flex-wrap gap-1"], key: $"{piece.Id}-move", content: row =>
            {
                foreach (var (way, icon, dx, dy) in new[] { ("left", "arrow-left", -20, 0), ("right", "arrow-right", 20, 0), ("to the back", "arrow-up", 0, -20), ("to the front", "arrow-down", 0, 20) })
                {
                    row.Button([Button.GhostSm], icon: icon, ariaLabel: $"Move the {placed.Item.Name} {way}", key: way, onClick: async () => Move(piece.Id, piece.X + dx, piece.Y + dy));
                }
            });
        }
    });

    private void RenderAdd(IView root) => root.Dialog(
        title: "Add a piece",
        open: _adding.Value,
        onOpenChange: async open => _adding.Value = open,
        contentStyle: ["default", "max-w-2xl"],
        content: dialog =>
        {
            dialog.Row(["flex-wrap gap-1.5"], content: groups =>
            {
                foreach (var group in Catalog.All.Select(i => i.Group).Distinct())
                {
                    groups.Toggle([Toggle.DefaultSm, "rounded-full border border-border px-3 text-sm data-[state=on]:border-foreground data-[state=on]:bg-foreground data-[state=on]:text-background"], value: _group.Value == group, key: group, content: toggle => toggle.Text(text: group), onValueChange: async _ => _group.Value = group);
                }
            });

            dialog.Grid(["mt-4 max-h-[55dvh] grid-cols-3 gap-2 overflow-y-auto md:grid-cols-5"], content: grid =>
            {
                foreach (var item in Catalog.All.Where(i => i.Group == _group.Value))
                {
                    grid.Button(["flex h-32 flex-col items-center justify-end gap-2 rounded-2xl bg-muted p-2 text-center hover:bg-border"], key: item.Kind, ariaLabel: item.Name, onClick: async () =>
                    {
                        _adding.Value = false;
                        Add(item.Kind);
                    }, content: button =>
                    {
                        button.Image(["min-h-0 max-w-full flex-1 object-contain"], src: $"/furniture/{item.Kind}_SE.png", alt: "");
                        button.Text(["block text-xs leading-tight"], text: item.Name);
                    });
                }
            });

            dialog.Text(["mt-3 block text-xs text-muted-foreground"], text: "Furniture by Kenney, kenney.nl");
        });

    private void RenderAbout(IView root) => root.Dialog(
        title: "About Dollhouse",
        open: _about.Value,
        onOpenChange: async open => _about.Value = open,
        contentStyle: ["default", "max-w-md"],
        content: dialog =>
        {
            dialog.Text(["block text-sm"], text: $"What you ask the decorators for goes to OpenAI. For a photo, the picture of the room and its list of furniture go there too. OpenAI keeps them for up to 30 days and trains no models on them. Your house and your last {MostPhotos} photos are kept here until you delete them, or until you haven't opened Dollhouse for {Keeping.Lifetime.Days} days.");
            dialog.Text(["mt-3 block text-sm text-muted-foreground"], text: $"A day has {Allowance.MostPhotos} photos and {Allowance.MostRooms} rooms for the decorators. A whole house is {House.RoomCount} rooms.");
            dialog.AlertDialog(title: "Delete your data?", description: "Your house, its undo steps and all your photos are deleted for good, and you start again with the first house. Only today's count of photos and rooms stays.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync, key: "erase",
                trigger: button => button.Button([Button.OutlineErrorSm, "mt-4 rounded-full"], text: "Delete my data"));
        });

    private void RenderPhotos(IView root)
    {
        var photos = _photos.ValueFor(UserId);

        root.Dialog(
            title: "Photos",
            open: _album.Value,
            onOpenChange: async open => _album.Value = open,
            contentStyle: ["default", "max-w-4xl"],
            content: dialog => dialog.Grid(["max-h-[70dvh] grid-cols-2 gap-2 overflow-y-auto md:grid-cols-3"], content: grid =>
            {
                foreach (var photo in photos)
                {
                    grid.Button(["overflow-hidden rounded-xl p-0"], key: photo.Path, ariaLabel: $"Photo of the {photo.Room}", onClick: async () =>
                    {
                        _album.Value = false;
                        _open.Value = photo.Path;
                    }, content: button => button.Image(["aspect-[3/2] w-full bg-muted object-cover"], assetUri: app.Files.Private.GetAssetUri(photo.Small), alt: photo.Room));
                }
            }));

        if (photos.FirstOrDefault(p => p.Path == _open.Value) is { } open)
        {
            root.Column(["absolute inset-0 z-30 items-center justify-center gap-4 bg-background p-4 motion-[0:opacity-0,100:opacity-100] motion-duration-700ms md:p-8"], key: open.Path, content: page =>
            {
                page.Image(["min-h-0 max-w-full flex-1 rounded-2xl object-contain"], assetUri: app.Files.Private.GetAssetUri(open.Path), alt: $"Photograph of the {open.Room}");
                page.Row(["items-center gap-2"], content: row =>
                {
                    row.Button([Button.PrimaryLg, "rounded-full"], text: "Back to the dollhouse", onClick: async () => _open.Value = null);
                    row.Button([Button.OutlineErrorLg, "rounded-full"], icon: "trash", ariaLabel: "Delete this photo", onClick: async () => await DeletePhotoAsync(open));
                });
            });
        }
    }
}
