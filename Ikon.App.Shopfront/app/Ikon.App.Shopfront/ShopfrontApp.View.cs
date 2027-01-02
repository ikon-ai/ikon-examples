public partial class ShopfrontApp
{
    private const string Round = "rounded-full";
    private const string Title = "font-heading font-extrabold tracking-tight leading-[1.02] text-balance";
    private const string Icon = "size-10 shrink-0 rounded-full p-0";
    private const long LargestUpload = 25 * 1024 * 1024;

    /// <summary>Wishes that show what can be asked for.</summary>
    private static readonly string[] Ideas = ["More playful", "For Christmas", "In Finnish and German", "Make it look handmade"];

    /// <summary>Photos for somebody who has none at hand, in public/samples.</summary>
    private static readonly (string File, string Name)[] Samples = [("coffee-pot", "A steel coffee pot"), ("slippers", "Woolly slippers"), ("cup", "A white cup")];

    private void Render(UIView view)
    {
        if (!InRoom)
        {
            RenderShopPage(view);
            return;
        }

        view.Column(["h-dvh w-full overflow-hidden bg-background text-foreground"], content: page =>
        {
            Header(page);
            Problem(page);
            page.Box(["relative flex min-h-0 w-full flex-1"], key: "middle", content: middle =>
            {
                if (_project.Value == null && _making.Value is { } making)
                {
                    MakingWall(middle, making);
                }
                else if (_examples.Count > 0 || _project.Value != null)
                {
                    CampaignWall(middle);
                }
            });
            Dock(page);
            InviteDialog(page);
            TakeDialog(page);
        });
    }

    private void Problem(UIView view)
    {
        if (_problem.Value is { } problem)
        {
            view.Box(["mx-auto w-full max-w-2xl shrink-0 px-4 pb-2"], key: "problem", content: box => box.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
        }
    }

    private void Header(UIView view)
    {
        var project = _project.Value;
        view.Row(["w-full shrink-0 items-center gap-1.5 px-3 py-2 md:gap-2 md:px-6 md:py-3"], key: "header", content: row =>
        {
            row.Image(["size-8 md:size-9"], src: "/favicon-192.png", alt: "");
            row.Text(["mr-auto font-heading text-xl font-extrabold tracking-tight md:text-2xl"], "Shopfront");

            if (project == null || _making.Value != null)
            {
                MineMenu(row);
                return;
            }

            row.Row(["shrink-0 items-center gap-1.5 md:gap-2"], key: "actions", content: actions =>
            {
                actions.Button([Button.GhostMd, Icon], icon: "undo-2", ariaLabel: "Undo", tooltip: project.History.CanUndo is { } undo ? $"Undo: {undo}" : "Undo", disabled: project.History.CanUndo == null, disabledReason: "Nothing to undo", onClick: () => GoAsync(h => h.Undo()));
                actions.Button([Button.GhostMd, Icon], icon: "redo-2", ariaLabel: "Redo", tooltip: project.History.CanRedo is { } redo ? $"Redo: {redo}" : "Redo", disabled: project.History.CanRedo == null, disabledReason: "Nothing to redo", onClick: () => GoAsync(h => h.Redo()));
                LanguageSwitch(actions, project.Now);
                MineMenu(actions);
                actions.Button([Button.SecondaryMd, Round, "border-0 bg-card max-md:size-10 max-md:p-0"], icon: "user-plus", ariaLabel: "Invite", onClick: async () => _isInviting.Value = true, content: Wide("Invite", "user-plus"));
                actions.Button([Button.PrimaryMd, Round, "max-md:size-10 max-md:p-0"], icon: "download", ariaLabel: "Take it away", onClick: async () => _isTaking.Value = true, content: Wide("Take it away", "download"));
            });
        });
    }

    /// <summary>A button with its words on a wide page, and only its icon on a phone.</summary>
    private static Action<UIView> Wide(string text, string icon) => view =>
    {
        view.Icon(["size-5"], name: icon);
        view.Text(["hidden pl-2 md:inline"], text);
    };

    private void LanguageSwitch(UIView view, Campaign campaign)
    {
        if (campaign.Copies.Count < 2)
        {
            return;
        }

        view.Select(ariaLabel: "Language", triggerStyle: ["default", "h-10 w-auto shrink-0 rounded-full border-0 bg-card"], value: campaign.CopyIn(_language.Value).Language,
            options: [.. campaign.Copies.Select(c => new SelectOption(c.Language, Languages.Find(c.Language).Own))], onValueChange: async code => _language.Value = code);
    }

    /// <summary>The person's other campaigns, and a new one.</summary>
    private void MineMenu(UIView view)
    {
        var others = _mine.Value.All.Where(m => m.Room != app.SessionIdentity.Room).ToList();

        if (others.Count == 0 && _project.Value == null && string.IsNullOrEmpty(_name.Value))
        {
            return;
        }

        view.DropdownMenu(key: "mine", align: Align.End, trigger: t => t.Button([Button.GhostMd, Icon], icon: "layout-grid", ariaLabel: "Your campaigns"), contentStyle: ["default", "max-h-96 w-72 overflow-y-auto"], content: menu =>
        {
            menu.Link(["flex items-center gap-3 rounded-xl p-2 font-semibold text-foreground no-underline hover:bg-muted"], href: "/?new=1", rel: "external", content: link =>
            {
                link.Box(["grid size-12 shrink-0 place-items-center rounded-xl bg-muted"], content: box => box.Icon(["size-5"], name: "plus"));
                link.Text([], "New campaign");
            });

            foreach (var mine in others)
            {
                menu.Link(["flex items-center gap-3 rounded-xl p-2 text-foreground no-underline hover:bg-muted"], key: mine.Room, href: app.JoinUrl(new { room = mine.Room }), rel: "external", content: link =>
                {
                    link.Box(["size-12 shrink-0 rounded-xl bg-muted p-1"], content: box => box.Image(["size-full object-contain"], src: mine.Picture, alt: ""));
                    link.Text(["min-w-0 truncate"], mine.Name);
                });
            }

            menu.Box([Menu.Separator]);
            menu.Button([Menu.ItemDestructive, "text-base"], "Delete my data", icon: "trash-2", onClick: async () => _isErasing.Value = true);
        });
        view.AlertDialog(open: _isErasing.Value, onOpenChange: async open => _isErasing.Value = open, title: "Delete all your data?", description: "Your name, comments, hearts and all campaigns you made, with their pictures and shop pages. This can't be undone.", cancelLabel: "Keep it", actionLabel: "Delete everything", destructive: true, onAction: async () =>
        {
            _isErasing.Value = false;
            await DeleteMineAsync();
        });
    }

    private static void MakingWall(UIView view, Making making)
    {
        if (making.Problem.Length == 0)
        {
            view.WallInMaking(making, ["size-full"], key: "wall");
        }
    }

    private void CampaignWall(UIView view)
    {
        var project = _project.Value;
        var campaign = project?.Now ?? Shown.Campaign;
        IEnumerable<Scene> scenes = project == null ? Shown.Scenes : [.. Piece.WithScene.Select(p => project.SceneOf(p.Id)).OfType<Scene>()];
        view.Wall(campaign, _language.Value, scenes, project, _piece.Value, _order.Value, Me, _making.Value, new WallNodes.Actions(
            async piece => _piece.Value = piece,
            async (slot, words) => await RewriteAsync(campaign.CopyIn(_language.Value).Language, slot, words),
            async trouble =>
            {
                _order.Value = null;

                if (trouble.Length > 0)
                {
                    Log.Instance.Warning($"The files of room {app.SessionIdentity.Room} were not made: {trouble}");
                    _problem.Value = "The files couldn't be made in this browser. Try again.";
                }
            }), ["min-w-0 flex-1"], key: "wall");

        if (_piece.Value is { } open)
        {
            PiecePanel(view, open, campaign, project);
        }
    }

    /// <summary>What people say about one piece, and the piece as a file.</summary>
    private void PiecePanel(UIView view, PieceId id, Campaign campaign, Project? project)
    {
        var piece = Piece.Of(id);
        var isMine = project?.Picks.GetValueOrDefault(id)?.Contains(Me) == true;
        var picks = project?.Picks.GetValueOrDefault(id)?.Count ?? 0;
        view.Column(["shrink-0 gap-3 bg-card p-4 md:mb-3 md:mr-4 md:w-80 md:rounded-[1.25rem] max-md:absolute max-md:inset-x-0 max-md:bottom-0 max-md:max-h-[45%] max-md:rounded-t-[1.25rem] max-md:shadow-[0_-12px_40px_rgba(58,13,28,0.18)]"], key: "panel", content: panel =>
        {
            panel.Row(["shrink-0 items-center gap-1"], content: top =>
            {
                top.Column(["mr-auto min-w-0"], content: names =>
                {
                    names.Heading(["font-heading text-xl font-bold leading-tight"], text: piece.Name, level: 2);
                    names.Text(["text-sm text-muted-foreground"], $"{piece.Width} × {piece.Height}");
                });

                if (project != null)
                {
                    top.Button([Button.GhostMd, "h-10 shrink-0 gap-1.5 rounded-full px-3", isMine ? "bg-brand text-brand-foreground hover:bg-brand" : ""], ariaLabel: isMine ? "Not a favourite any more" : "Pick as a favourite", tooltip: "Favourite", onClick: () => PickAsync(id), content: b =>
                    {
                        b.Icon(["size-5"], name: "heart");
                        b.Text(["tabular-nums"], picks > 0 ? $"{picks}" : "");
                    });
                }

                top.Button([Button.GhostMd, Icon], icon: "download", ariaLabel: $"Download the {piece.Name.ToLowerInvariant()}", tooltip: "Download", disabled: _order.Value != null, onClick: () => TakeAsync(id));
                top.Button([Button.GhostMd, Icon], icon: "x", ariaLabel: "Close", onClick: async () => _piece.Value = null);
            });
            TruthLine(panel, campaign, piece, project);

            if (id == PieceId.Film)
            {
                FilmWords(panel, campaign.CopyIn(_language.Value));
            }

            panel.Column(["min-h-0 flex-1 gap-3 overflow-y-auto"], key: "notes", content: list =>
            {
                foreach (var note in project?.Notes.Where(n => n.Piece == id) ?? [])
                {
                    list.Column(["gap-0.5 rounded-xl bg-muted px-4 pb-3 pt-2"], key: note.Id, content: said =>
                    {
                        said.Row(["items-center justify-between gap-2"], content: who =>
                        {
                            who.Text(["font-semibold"], note.Name);

                            if (note.Who == Me || project!.Owner == Me)
                            {
                                who.Button([Button.GhostSm, "size-7 rounded-full p-0"], icon: "x", ariaLabel: $"Delete: {note.Text}", onClick: () => UnsayAsync(note.Id));
                            }
                        });
                        said.Text(["break-words"], note.Text);
                    });
                }
            });

            // Nobody else sees an example, so there is nobody to talk to
            if (project == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(_name.Value))
            {
                panel.TextField(["default", "shrink-0"], bind: _nameDraft, placeholder: "Your name", ariaLabel: "Your name", maxLength: 24);
            }

            panel.Composer(["default", "shrink-0"], key: "say", value: _noteDraft.Value, placeholder: "Comment", ariaLabel: "Comment", maxRows: 3, sendLabel: "Send", onValueChange: async text => _noteDraft.Value = text, onSubmit: text => SayAsync(id, text));
        });
    }

    /// <summary>The words that are gone again when the film ends, so they can't be tapped there.</summary>
    private void FilmWords(UIView view, Copy copy) => view.Column(["shrink-0 gap-2"], key: "film", content: fields =>
    {
        foreach (var slot in new[] { Slot.FilmOne, Slot.FilmTwo })
        {
            fields.TextField(["default"], key: $"{slot} {copy[slot]}", label: Copy.LabelOf(slot), defaultValue: copy[slot], maxLength: Copy.LongestOf(slot), onSubmit: words => RewriteAsync(copy.Language, slot, words));
        }
    });

    /// <summary>Says which part of a piece is the photo and which was made.</summary>
    private static void TruthLine(UIView view, Campaign campaign, Piece piece, Project? project)
    {
        // The film ends in the place of the square post
        var place = piece.Id == PieceId.Film ? PieceId.Post : piece.Id;
        var hasScene = Piece.Of(place).HasScene && project?.SceneOf(place)?.IsLost != true;
        view.Column(["shrink-0 gap-1 text-sm text-muted-foreground"], key: "truth", content: lines =>
        {
            Line("camera", campaign.Product.Truth == Truth.Photo ? "The product is the photo's own pixels" : "AI cleaned the glass in the photo. Its shape and colours were compared with the photo");
            Line(hasScene ? "sparkles" : "shapes", hasScene ? "The place around the product is made by AI" : "The background is drawn in the campaign's colours");

            void Line(string icon, string text) => lines.Row(["items-start gap-2"], key: icon, content: row =>
            {
                row.Icon(["mt-0.5 size-4 shrink-0"], name: icon);
                row.Text([], text);
            });
        });
    }

    private void Dock(UIView view)
    {
        // On a phone an open piece needs the room
        var isHidden = _piece.Value != null && _making.Value == null;
        view.Column(["w-full shrink-0 items-center gap-2 px-4 pb-4 pt-2 md:pb-5", isHidden ? "max-md:hidden" : ""], key: "dock", content: dock =>
        {
            if (_making.Value is { Problem.Length: > 0 } stopped)
            {
                dock.Column(["m-auto w-full max-w-lg items-center gap-4 pb-[24dvh] text-center"], key: "stopped", content: box =>
                {
                    box.Heading([Title, "text-2xl md:text-4xl"], text: stopped.Problem, level: 1);
                    PhotoButton(box, "Try another photo");
                    box.Button([Button.GhostMd, Round], "Back to the examples", onClick: async () => _making.Value = null);
                });
            }
            else if (_making.Value is { } making)
            {
                dock.Row(["h-14 items-center gap-3"], key: "making", content: row =>
                {
                    row.Spinner(["size-5"]);
                    row.Heading(["font-heading text-xl font-bold"], text: making.Words, level: 1);
                });
            }
            else if (_project.Value is { } project)
            {
                Wishes(dock, project);
            }
            else
            {
                Welcome(dock);
            }
        });
    }

    private void Welcome(UIView view)
    {
        view.Box(["flex w-full max-w-7xl flex-col items-center gap-3 md:flex-row md:justify-between md:gap-6"], key: "welcome", content: row =>
        {
            row.Column(["items-center gap-1 md:max-w-sm md:items-start"], content: words =>
            {
                words.Heading([Title, "text-center text-2xl md:text-left md:text-3xl"], text: "One photo becomes a whole campaign", level: 1);
                words.Text(["text-center text-xs text-muted-foreground md:text-left"], "Your photo goes to AI services that check it, cut out the product and describe it. They may keep it for a while.");
            });
            PhotoButton(row, "Add a photo of your product");
            row.Row(["items-center gap-5"], content: small =>
            {
                Thumbs(small, "Examples", "examples", content: thumbs =>
                {
                    for (var i = 0; i < _examples.Count; i++)
                    {
                        var (at, example) = (i, _examples[i]);
                        Thumb(thumbs, example.Id, example.Campaign.Product.Cutout.Url, $"Example: {example.Campaign.Copies[0][Slot.Name]}", "object-contain p-1", isOn: Shown.Id == example.Id, async () =>
                        {
                            _example.Value = at;
                            _piece.Value = null;
                        });
                    }
                });
                Thumbs(small, "No photo? Use ours", "samples", content: thumbs =>
                {
                    foreach (var (file, name) in Samples)
                    {
                        Thumb(thumbs, file, $"/samples/{file}-small.jpg", $"Make a campaign from our photo: {name}", "object-cover", isOn: false, async () => Start(await app.Files.Public.ReadBytesAsync($"samples/{file}.jpg")));
                    }
                });
            });
        });
    }

    private static void Thumbs(UIView view, string label, string key, Action<UIView> content) => view.Column(["items-start gap-1"], key: key, content: column =>
    {
        column.Text(["text-xs text-muted-foreground md:text-sm"], label);
        column.Row(["gap-1.5"], content: content);
    });

    private static void Thumb(UIView view, string key, string picture, string label, string fit, bool isOn, Func<Task> onClick) =>
        view.Button([$"size-12 shrink-0 overflow-hidden rounded-xl bg-card p-0 md:size-14 {(isOn ? "ring-[3px] ring-brand" : "")}"], key: key, ariaLabel: label, tooltip: label, onClick: onClick, content: b => b.Image([$"size-full {fit}"], src: picture, alt: ""));

    private void PhotoButton(UIView view, string text) =>
        view.FileUpload([Button.PrimaryLg, "h-14 cursor-pointer gap-2.5 rounded-full px-7 text-lg font-bold shadow-[0_10px_30px_rgba(163,18,58,0.35)] md:h-16 md:px-9 md:text-xl"], key: "photo", accept: ["image/*"], maxFileSize: LargestUpload, allowPaste: true, ariaLabel: text,
            maxImageDimension: PhotoSize, imageQuality: 0.92, imageFormat: UploadImageFormat.Jpeg,
            onValidationError: async args => _problem.Value = args.Size > LargestUpload ? "That file is too large. Choose a photo under 25 MB." : "That file isn't a photo this page can read. Use a JPEG or PNG.",
            onUploadError: async _ => _problem.Value = "The photo didn't arrive. Try again.",
            onUploadComplete: async args =>
            {
                if (args.LocalTempFilePath is { } path)
                {
                    var photo = await File.ReadAllBytesAsync(path);
                    File.Delete(path);

                    try
                    {
                        Start(photo);
                    }
                    catch (UserException refused)
                    {
                        // The upload itself went well, so the page has to say it here
                        _problem.Value = refused.Message;
                    }
                }
            },
            content: inside => inside.Row(["items-center gap-2.5"], content: row =>
            {
                row.Icon(["size-6"], name: "camera");
                row.Text(["whitespace-nowrap"], text);
            }));

    /// <summary>The one thing that is worth asking, because a photo can't tell it.</summary>
    private void PriceQuestion(UIView view)
    {
        view.Row(["max-w-full flex-wrap items-center justify-center gap-2"], key: "price", content: row =>
        {
            row.Text(["shrink-0 font-semibold"], "What does it cost?");
            row.TextField(["default", "h-9 w-24 rounded-full border-0 bg-card"], bind: _priceDraft, placeholder: "€24", ariaLabel: "What does it cost?", maxLength: 24, onSubmit: async _ => await PriceAsync(_priceDraft.Value));
            row.Row(["shrink-0 flex-wrap gap-1"], key: "answers", content: answers =>
            {
                answers.Button([Button.PrimarySm, Round], "Add", disabled: string.IsNullOrWhiteSpace(_priceDraft.Value), disabledReason: "Write the price", onClick: () => PriceAsync(_priceDraft.Value));
                answers.Button([Button.GhostSm, Round], "Skip", onClick: () => PriceAsync(""));
            });
        });
    }

    private void Wishes(UIView view, Project project)
    {
        var changing = _changing.Value;

        if (!project.IsPriceAsked && project.Now.Price.Length == 0)
        {
            PriceQuestion(view);
        }
        else
        {
            view.Row(["max-w-full gap-2 overflow-x-auto"], key: "ideas", content: row =>
            {
                foreach (var idea in Ideas)
                {
                    row.Button([Button.SecondarySm, "shrink-0 rounded-full border-0 bg-card/70"], key: idea, text: idea, disabled: changing != null, disabledReason: "Another change is being made", onClick: () => WishAsync(idea));
                }
            });
        }

        view.Box(["w-full max-w-2xl"], key: "wish", content: box => box.Composer(["default", "w-full border-0 bg-card"], key: "field", value: changing ?? _wish.Value, placeholder: "Say what to change", ariaLabel: "Say what to change", maxRows: 3, busy: changing != null, sendLabel: "Change it",
            onValueChange: async text => _wish.Value = text, onSubmit: WishAsync, onTalk: async said => await WishAsync(said)));
    }

    private void InviteDialog(UIView view)
    {
        var link = app.JoinUrl(new { room = app.SessionIdentity.Room });
        view.Dialog(["default"], open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, title: "Work on it together", description: "Whoever has this link can change the campaign, comment and pick favourites.", contentStyle: ["default", "max-w-sm"], contentSlot: dialog => dialog.Column(["items-center gap-4"], content: body =>
        {
            body.Box(["rounded-2xl bg-white p-3"], content: b => b.QR(["size-44"], value: link, size: 176, alt: "Open the campaign on a phone"));
            body.CopyField(link, clamp: true, style: ["default", "w-full min-w-0"]);
        }));
    }

    private void TakeDialog(UIView view)
    {
        var project = _project.Value;
        view.Dialog(["default"], open: _isTaking.Value, onOpenChange: async open => _isTaking.Value = open, title: "Take it away", contentStyle: ["default", "max-w-md"], contentSlot: dialog => dialog.Column(["gap-5"], content: body =>
        {
            body.Column(["gap-2"], key: "zip", content: zip =>
            {
                var isWorking = _order.Value != null;
                zip.Button([Button.PrimaryLg, Round, "w-full"], isWorking ? "Making the files" : "Everything as one zip", icon: isWorking ? "loader-circle" : "download", disabled: isWorking, disabledReason: "The files are being made", onClick: () => TakeAsync(null));
                zip.Text(["text-sm text-muted-foreground"], $"Six pieces at full size{(project?.Now.Copies.Count > 1 ? ", in every language" : "")}. Open a piece to download only that one.");
            });
            body.Column(["gap-2 border-t border-border pt-5"], key: "page", content: page =>
            {
                page.Heading(["font-heading text-lg font-bold"], text: "Shop page", level: 3);

                if (project is not { PageId.Length: > 0 })
                {
                    page.Text(["text-muted-foreground"], "A page anybody can open, marked as a preview. Nothing is sold on it.");
                    page.OnlyHumansCan(what: "put the shop page online", content: only => only.Button([Button.SecondaryLg, Round, "w-full"], "Put it online", onClick: PublishAsync));
                    return;
                }

                page.CopyField(app.JoinUrl(new { shop = project.PageId }), clamp: true, style: ["default", "w-full min-w-0"]);
                page.Row(["flex-wrap gap-2"], content: row =>
                {
                    row.Link([Button.SecondaryMd, Round], "Open", href: app.JoinUrl(new { shop = project.PageId }), target: "_blank", rel: "external");
                    row.OnlyHumansCan(what: "put the shop page online", content: only => only.Button([Button.SecondaryMd, Round], "Update it", onClick: PublishAsync));
                    row.OnlyHumansCan(what: "take the shop page offline", content: only => only.Button([Button.GhostMd, Round], "Take it offline", onClick: UnpublishAsync));
                });
            });

            if (WhyNotDelete == null)
            {
                body.AlertDialog(title: "Delete this campaign?", description: "Its pictures, comments and shop page are deleted here for good. The AI services that got the photo may keep it for a while.", cancelLabel: "Keep it", actionLabel: "Delete", destructive: true, onAction: async () =>
                {
                    _isTaking.Value = false;
                    await DeleteAsync();
                }, trigger: t => t.Button([Button.OutlineErrorSm, Round, "self-start"], "Delete the campaign"));
            }

            body.Text(["text-xs text-muted-foreground"], key: "credits", text: "Lettering under the SIL Open Font License: Bricolage Grotesque, Fraunces, Anton, Unbounded, Instrument Serif, Caveat Brush, Baloo 2, Space Grotesk and Figtree. The example products are invented, and their photos were made with AI.");
        }));
    }
}
