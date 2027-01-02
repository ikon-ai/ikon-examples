/// <summary>The page: the meadow fills it, and everything else is a scrap of paper on top.</summary>
public partial class DoodlebeastApp
{
    /// <summary>A scrap of paper that lies on the meadow.</summary>
    private const string Scrap = "rounded-md bg-card text-foreground shadow-[0_3px_0_rgba(43,42,51,0.08),0_10px_24px_rgba(43,42,51,0.18)]";
    private const string Round = "size-11 shrink-0 rounded-full p-0";

    private static readonly string[] Title = ["font-heading text-2xl leading-tight"];
    private const string WhereWordsGo = "What you type or say to a creature, and the names you give, are read by AI services of Google and OpenAI before anybody else sees an answer or a name. Speech is turned into text by Whisper at Groq, which keeps none of it. Nobody else in the meadow sees or hears what you said.";
    private const string HowLongItStays = "Your creatures stay until you delete them, or until nobody has opened them for 90 days. Delete one on its card or in the album, or everything with Delete my data.";
    private const string WhereItGoes = "Only the drawing on the paper is kept: the photo is gone as soon as the creature is cut out. AI services of Google and OpenAI read and check the cut-out. They don't train on it and may keep it for a while.";

    private static readonly string[] Starters = ["starters/1-bird.png", "starters/2-spider.png", "starters/3-ghost.png"];

    private void Render(UIView view)
    {
        if (IsPage)
        {
            RenderPage(view);
            return;
        }

        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: page =>
        {
            if (!_isLoaded.Value)
            {
                page.Column(["absolute inset-0 items-center justify-center gap-3 p-6 text-center"], content: gone =>
                {
                    gone.Text(["font-heading text-3xl"], "The meadow can't be reached");
                    gone.Text(["text-lg text-muted-foreground"], "Nothing is lost. Try again in a moment.");
                    gone.Button([Button.PrimaryLg, "rounded-full"], "Try again", href: app.JoinUrl(new { room = Room }), rel: "external");
                });
                return;
            }

            page.Meadow(_beasts.Value, _scene.Value, _chosen.Value, _making.Value, _happening.Value, async id => Touch(id), style: ["absolute inset-0"], key: "meadow");
            Header(page);
            Card(page);
            Dock(page);
            MakeDialog(page);
            DrawDialog(page);
            CameraDialog(page);
            AlbumDialog(page);
            InviteDialog(page);
            ShareDialog(page);
            AboutDialog(page);
            EraseDialog(page);
        });
    }

    private void Header(UIView view) => view.Row(["pointer-events-none absolute inset-x-0 top-0 items-start justify-between gap-2 p-3 md:p-5"], key: "header", content: row =>
    {
        row.Box([Scrap, "pointer-events-auto -rotate-2 px-4 py-1.5 md:px-5 md:py-2"], content: scrap => scrap.Text(["font-heading text-2xl leading-none md:text-3xl"], "Doodlebeast"));
        row.Row(["pointer-events-auto items-center gap-2"], content: actions =>
        {
            actions.Button([Button.SecondaryMd, Scrap, Round, "border-0"], icon: "book-heart", ariaLabel: "Album", tooltip: "Album", onClick: OpenAlbumAsync);
            actions.Button([Button.SecondaryMd, Scrap, Round, "border-0"], icon: "user-plus", ariaLabel: "Invite", tooltip: "Invite", onClick: async () => _panel.Value = Panel.Invite);
            actions.DropdownMenu(key: "more", open: _isMenuOpen.Value, onOpenChange: async open => _isMenuOpen.Value = open, align: Align.End, trigger: t => t.Button([Button.SecondaryMd, Scrap, Round, "border-0"], icon: "ellipsis", ariaLabel: "More"), contentStyle: ["default", "w-56"], content: menu =>
            {
                menu.Button([Menu.Item, "text-base"], "New meadow", icon: "plus", href: "/?new=1", rel: "external");
                menu.Button([Menu.Item, "text-base"], "Your data", icon: "shield-check", onClick: async () => Open(Panel.About));
                menu.Box([Menu.Separator]);
                menu.Button([Menu.ItemDestructive, "text-base"], "Delete my data", icon: "trash-2", onClick: async () => Open(Panel.Erase));
            });
        });
    });

    /// <summary>Opens a dialog from the menu, which closes.</summary>
    private void Open(Panel panel)
    {
        _isMenuOpen.Value = false;
        _panel.Value = panel;
    }

    /// <summary>The one thing to do: make a creature. While one is being made, what is happening to it.</summary>
    private void Dock(UIView view) => view.Column(["pointer-events-none absolute inset-x-0 bottom-0 items-center gap-2 p-4 pb-5 md:pb-7"], key: "dock", content: dock =>
    {
        if (_problem.Value is { } problem)
        {
            dock.Box(["pointer-events-auto w-full max-w-md"], key: "problem", content: box => box.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
        }

        if (_making.Value is { Problem: { } why })
        {
            dock.Column([Scrap, "pointer-events-auto w-full max-w-md gap-3 p-5"], key: "refused", content: note =>
            {
                note.Text(["text-lg leading-snug"], why);
                note.Button([Button.PrimaryMd, "self-end rounded-full"], "Try another", onClick: async () =>
                {
                    _making.Value = null;
                    _panel.Value = Panel.Make;
                });
            });
            return;
        }

        if (_making.Value is { } making)
        {
            dock.Row([Scrap, "pointer-events-auto items-center gap-3 px-5 py-3"], key: "making", content: row =>
            {
                row.Spinner(["size-5 text-brand-secondary"]);
                row.Text(["font-heading text-xl"], making.Words);
            });
            return;
        }

        // The card of a chosen creature takes the bottom of a phone's screen
        var hidden = _chosen.Value != null ? "max-md:hidden" : "";

        // The day's limit and a full meadow show here, before anybody draws for nothing
        var whyNot = WhyNotMake ?? UsedToday.WhyNotMake();

        if (IsCamera)
        {
            dock.Column([Scrap, $"pointer-events-auto w-full max-w-md gap-3 p-4 {hidden}"], key: "camera-dock", content: note =>
            {
                if (whyNot == null)
                {
                    Choices(note);
                }
                else
                {
                    note.Text(["text-lg leading-snug"], whyNot);
                }
            });
            return;
        }

        dock.Button([Button.PrimaryLg, $"pointer-events-auto h-14 gap-2.5 rounded-full px-8 text-xl shadow-[0_4px_0_rgba(43,42,51,0.25),0_12px_26px_rgba(232,69,44,0.35)] {hidden}"], "New creature", icon: "pencil", key: "new",
            disabled: whyNot != null, disabledReason: whyNot, onClick: async () => _panel.Value = Panel.Make);
    });

    /// <summary>The three ways to show a drawing.</summary>
    private void Choices(UIView view)
    {
        view.Row(["w-full gap-2"], content: row =>
        {
            row.Button([Button.PrimaryLg, "h-14 flex-1 gap-2 rounded-full text-lg"], "Camera", icon: "camera", onClick: async () => _panel.Value = Panel.Camera);
            PhotoButton(row);
            row.Button([Button.SecondaryLg, "h-14 flex-1 gap-2 rounded-full border-0 bg-muted text-lg"], "Draw", icon: "pen-tool", onClick: async () => _panel.Value = Panel.Draw);
        });
        view.Text(["text-sm leading-snug text-muted-foreground"], WhereItGoes);
    }

    private void PhotoButton(UIView view) =>
        view.FileUpload([Button.SecondaryLg, "h-14 flex-1 cursor-pointer gap-2 rounded-full border-0 bg-muted text-lg"], key: "photo", accept: ["image/*"], maxFileSize: LargestUpload, allowPaste: true, ariaLabel: "Photo",
            maxImageDimension: PhotoSize, imageQuality: 0.9, imageFormat: UploadImageFormat.Jpeg,
            onValidationError: async args => _problem.Value = args.Size > LargestUpload ? "That file is too large. Choose a photo under 25 MB." : "That file isn't a picture this page can read. Use a JPEG or PNG.",
            onUploadError: async _ => _problem.Value = "The photo didn't arrive. Try again.",
            onUploadComplete: async args =>
            {
                if (args.LocalTempFilePath is { } path)
                {
                    byte[] photo;

                    try
                    {
                        photo = await File.ReadAllBytesAsync(path);
                    }
                    finally
                    {
                        // The upload is a temporary file, which goes as soon as it was read, also when it couldn't be
                        File.Delete(path);
                    }

                    try
                    {
                        Start(photo);
                    }
                    catch (UserException refused)
                    {
                        // Thrown from here it would be taken for a failed upload, and the person told that the photo didn't arrive
                        _problem.Value = refused.Message;
                    }
                }
            },
            content: button =>
            {
                button.Icon(["size-5"], name: "image");
                button.Text([], "Photo");
            });

    private void MakeDialog(UIView view) =>
        view.Dialog(["default"], titleStyle: Title, open: _panel.Value == Panel.Make, onOpenChange: async open => _panel.Value = open ? Panel.Make : Panel.None, title: "New creature", description: "Draw a creature on paper with strong lines and take its picture, or draw it right here.",
            contentStyle: ["default", "max-w-md"], contentSlot: dialog => dialog.Column(["gap-3"], content: body =>
            {
                // The dialog lies over the place where a problem shows otherwise
                if (_problem.Value is { } problem)
                {
                    body.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
                }

                Choices(body);
            }));

    private void DrawDialog(UIView view) =>
        view.Dialog(["default"], titleStyle: Title, open: _panel.Value == Panel.Draw, onOpenChange: async open => _panel.Value = open ? Panel.Draw : Panel.None, title: "Draw a creature", showHeader: false, showClose: true, closeLabel: "Close",
            contentStyle: ["default", "h-[760px] max-h-[92dvh] sm:max-w-4xl p-3 md:p-4"], contentSlot: dialog =>
            {
                if (_panel.Value == Panel.Draw)
                {
                    dialog.Pad([.. Starters.Select(s => $"/{s}")], async picture => Start(picture, isDrawn: true), _problem.Value, _keepsDrawing.Value, style: ["size-full"], key: "pad");
                }
            });

    private void CameraDialog(UIView view) =>
        view.Dialog(["default"], titleStyle: Title, open: _panel.Value == Panel.Camera, onOpenChange: async open => _panel.Value = open ? Panel.Camera : Panel.None, title: "Hold your drawing up", showHeader: false, showClose: true, closeLabel: "Close",
            contentStyle: ["default", "h-[760px] max-h-[92dvh] sm:max-w-4xl p-3 md:p-4"], contentSlot: dialog =>
            {
                if (_panel.Value == Panel.Camera)
                {
                    dialog.Camera(async picture => Start(picture), async () =>
                    {
                        _panel.Value = Panel.Make;
                        _problem.Value = "The camera can't be used here. Take a photo of the drawing and choose it with Photo.";
                    }, _problem.Value, style: ["size-full"], key: "camera");
                }
            });

    /// <summary>The creature that was touched: who it is, and what its visitor can do with it.</summary>
    private void Card(UIView view)
    {
        if (_chosen.Value is not { } id || _beasts.Value.FirstOrDefault(b => b.Id == id) is not { } beast || _making.Value != null)
        {
            return;
        }

        var isMine = beast.Owner == Me && !IsExample(id);
        view.Column([Scrap, "absolute inset-x-2 bottom-2 gap-2.5 p-3.5 md:inset-x-auto md:bottom-6 md:left-6 md:w-96 md:-rotate-1 md:gap-3 md:p-5"], key: $"card-{id}", content: card =>
        {
            card.Row(["items-start justify-between gap-2"], content: top =>
            {
                top.Column(["min-w-0 gap-0.5"], content: names =>
                {
                    names.Text(["truncate font-heading text-3xl leading-none"], beast.Nature.Name);
                    names.Text(["text-base text-muted-foreground"], beast.Rig.Gait switch { Gait.Fly => "flies", Gait.Walk => "walks", _ => "hops" });
                });
                top.Button([Button.GhostSm, "size-9 shrink-0 rounded-full p-0"], icon: "x", ariaLabel: "Close", onClick: async () => _chosen.Value = null);
            });

            card.Row(["gap-1.5 max-md:overflow-x-auto md:flex-wrap"], content: traits =>
            {
                for (var i = 0; i < beast.Nature.Traits.Count; i++)
                {
                    var because = beast.Nature.Because.ElementAtOrDefault(i) is { Length: > 0 } why ? $": {why}" : "";
                    traits.Text(["shrink-0 whitespace-nowrap rounded-full bg-muted px-3 py-0.5 text-base"], $"{beast.Nature.Traits[i].ToString().ToLowerInvariant()}{because}", key: $"trait-{i}");
                }
            });

            if (_isRenaming.Value && isMine)
            {
                card.Row(["items-end gap-2"], content: row =>
                {
                    row.TextField(["default", "min-w-0 flex-1"], bind: _nameDraft, label: "Name", maxLength: Nature.LongestName, autoFocus: true, onSubmit: name => RenameAsync(id, name));
                    row.Button([Button.PrimaryMd, "rounded-full"], "Save", disabled: _isBusy.Value, disabledReason: "The name is being checked", onClick: () => RenameAsync(id, _nameDraft.Value));
                });
            }
            else
            {
                var canListen = !_isCut.Value && UsedToday.HasMicrophone(_isHeld.Value, _isOwed.Value);
                card.Composer(["default", "w-full border-0 bg-muted"], key: "say", placeholder: $"Say something to {beast.Nature.Name}", ariaLabel: $"Say something to {beast.Nature.Name}", maxRows: 2, busy: _isBusy.Value, sendLabel: "Say it",
                    onSubmit: words => TalkAsync(id, words), onTalk: canListen ? said => HeardAsync(id, said) : null, onCaptureStart: _ => PressAsync(), onCaptureStop: async _ => Release(), talkModel: Hearing);
            }

            card.Row(["flex-wrap items-center gap-2"], content: actions =>
            {
                actions.Button([Button.SecondarySm, "rounded-full border-0 bg-muted"], "Share", icon: "link", onClick: async () => _panel.Value = Panel.Share);

                if (isMine)
                {
                    actions.Button([Button.SecondarySm, "rounded-full border-0 bg-muted"], "Rename", icon: "pencil", onClick: async () =>
                    {
                        _nameDraft.Value = beast.Nature.Name;
                        _isRenaming.Value = !_isRenaming.Value;
                    });
                }

                actions.Button([Button.SecondarySm, "rounded-full border-0 bg-muted"], "Send home", icon: "door-open", tooltip: IsExample(id) ? "Take the creature out of this meadow." : "Out of this meadow. It stays in its maker's album.", onClick: () => SendHomeAsync(id));

                if (isMine)
                {
                    actions.AlertDialog(titleStyle: Title, title: $"Delete {beast.Nature.Name}?", description: "The creature leaves every meadow, and its picture and page are deleted for good.", cancelLabel: "Keep it", actionLabel: "Delete", destructive: true, onAction: () => DeleteAsync(id),
                        trigger: t => t.Button([Button.OutlineErrorSm, "rounded-full"], "Delete", icon: "trash-2"));
                }
            });
        });
    }

    private void AlbumDialog(UIView view) =>
        view.Dialog(["default"], titleStyle: Title, open: _panel.Value == Panel.Album, onOpenChange: async open => _panel.Value = open ? Panel.Album : Panel.None, title: "Album", description: $"The creatures you have drawn, newest first, {MostMine} at most.",
            contentStyle: ["default", "max-h-[88dvh] sm:max-w-2xl"], contentSlot: dialog =>
            {
                var mine = _album.Value;

                if (mine.Count == 0)
                {
                    dialog.EmptyState(title: "No creatures yet", description: "Creatures you draw are kept here.", icon: "book-heart");
                    return;
                }

                dialog.ScrollArea(["max-h-[62dvh]"], content: scroll => scroll.Box(["grid grid-cols-2 gap-4 p-2 md:grid-cols-3"], content: grid =>
                {
                    foreach (var beast in mine)
                    {
                        var isHere = _beasts.Value.Any(b => b.Id == beast.Id);
                        grid.Column(["gap-2 rounded-md bg-muted p-3 odd:-rotate-1 even:rotate-1"], key: beast.Id, content: cell =>
                        {
                            cell.Link(["block aspect-square w-full"], href: app.JoinUrl(new { beast = beast.Id }), target: "_blank", ariaLabel: $"The page of {beast.Name}", content: link => link.Image(["size-full object-contain"], src: beast.Url, alt: beast.Name));
                            cell.Text(["truncate text-center font-heading text-xl"], beast.Name);
                            cell.Row(["justify-center gap-1.5"], content: row =>
                            {
                                row.Button([Button.SecondarySm, "rounded-full border-0 bg-card"], isHere ? "Here" : "Bring", disabled: isHere || WhyNotBring(beast.Id) != null, disabledReason: WhyNotBring(beast.Id), onClick: () => BringMineAsync(beast.Id));
                                row.AlertDialog(titleStyle: Title, title: $"Delete {beast.Name}?", description: "The creature leaves every meadow, and its picture and page are deleted for good.", cancelLabel: "Keep it", actionLabel: "Delete", destructive: true, onAction: () => DeleteAsync(beast.Id),
                                    trigger: t => t.Button([Button.OutlineErrorSm, "size-8 rounded-full p-0"], icon: "trash-2", ariaLabel: $"Delete {beast.Name}"));
                            });
                        });
                    }
                }));
                dialog.Row(["justify-end pt-2"], content: row => row.Button([Button.OutlineErrorSm, "rounded-full"], "Delete all", icon: "trash-2", onClick: async () => _panel.Value = Panel.Erase));
            });

    private void InviteDialog(UIView view)
    {
        var meadow = app.JoinUrl(new { room = Room });
        var camera = app.JoinUrl(new { room = Room, cam = 1 });
        view.Dialog(["default"], titleStyle: Title, open: _panel.Value == Panel.Invite, onOpenChange: async open => _panel.Value = open ? Panel.Invite : Panel.None, title: "A meadow for everybody", description: "Put this page on a big screen and scan the code with a phone. Take a picture of your drawing with the phone, and the creature walks onto the big screen.",
            contentStyle: ["default", "max-w-sm"], contentSlot: dialog => dialog.Column(["items-center gap-4"], content: body =>
            {
                body.Box(["rounded-md bg-white p-3"], content: b => b.QR(["size-44"], value: camera, size: 176, alt: "Open the camera for this meadow on a phone"));
                body.CopyField(meadow, label: "Or send the meadow's link", clamp: true, style: ["default", "w-full min-w-0"]);
                body.Text(["text-sm text-muted-foreground"], "Whoever has the link can add creatures, talk to them and send them home.");
            }));
    }

    private void ShareDialog(UIView view)
    {
        if (_chosen.Value is not { } id || _beasts.Value.FirstOrDefault(b => b.Id == id) is not { } beast)
        {
            return;
        }

        view.Dialog(["default"], titleStyle: Title, open: _panel.Value == Panel.Share, onOpenChange: async open => _panel.Value = open ? Panel.Share : Panel.None, title: $"Send {beast.Nature.Name} to a friend", description: $"Whoever opens this link sees {beast.Nature.Name} walk, and can take it into a meadow of their own.",
            contentStyle: ["default", "max-w-sm"], contentSlot: dialog => dialog.CopyField(app.JoinUrl(new { beast = id }), clamp: true, style: ["default", "w-full min-w-0"]));
    }

    private void AboutDialog(UIView view) =>
        view.Dialog(["default"], titleStyle: Title, open: _panel.Value == Panel.About, onOpenChange: async open => _panel.Value = open ? Panel.About : Panel.None, title: "Your data", contentStyle: ["default", "max-w-md"], contentSlot: dialog => dialog.Column(["gap-3 text-base leading-snug"], content: body =>
        {
            body.Text([], WhereItGoes);
            body.Text([], WhereWordsGo);
            body.Text([], HowLongItStays);
        }));

    private void EraseDialog(UIView view) =>
        view.AlertDialog(titleStyle: Title, open: _panel.Value == Panel.Erase, onOpenChange: async open => _panel.Value = open ? Panel.Erase : Panel.None, title: "Delete all your data?",
            description: "Every creature you drew, in every meadow, with its picture and page, and your album. This can't be undone. How much you have used today stays counted. The AI services that read a drawing may keep it for a while.",
            cancelLabel: "Keep it", actionLabel: "Delete everything", destructive: true, onAction: DeleteMineAsync);

    /// <summary>One creature on a page of its own, for whoever has its link.</summary>
    private void RenderPage(UIView view) => view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: page =>
    {
        if (_page.Value is not { } beast)
        {
            if (_isPageUnreachable.Value)
            {
                page.Column(["absolute inset-0 items-center justify-center gap-3 p-6 text-center"], content: gone =>
                {
                    gone.Text(["font-heading text-3xl"], "This creature can't be reached");
                    gone.Text(["text-lg text-muted-foreground"], "Nothing is lost. Try again in a moment.");
                    gone.Button([Button.PrimaryLg, "rounded-full"], "Try again", href: app.JoinUrl(new { beast = app.ClientParameters.Beast }), rel: "external");
                });
            }
            else if (_isPageMissing.Value)
            {
                page.Column(["absolute inset-0 items-center justify-center gap-3 p-6 text-center"], content: gone =>
                {
                    gone.Text(["font-heading text-3xl"], "This creature has gone");
                    gone.Text(["text-lg text-muted-foreground"], "It was deleted, or nobody opened it for 90 days. Draw one of your own.");
                    gone.Button([Button.PrimaryLg, "rounded-full"], "Open a meadow", href: "/", rel: "external");
                });
            }

            return;
        }

        page.Meadow([beast], "", null, null, "", async _ => { }, style: ["absolute inset-0"], key: "meadow");
        page.Row(["pointer-events-none absolute inset-x-0 top-0 items-start p-3 md:p-5"], content: row =>
            row.Link([Scrap, "pointer-events-auto -rotate-2 px-4 py-1.5 no-underline md:px-5 md:py-2"], href: "/", rel: "external", content: scrap => scrap.Text(["font-heading text-2xl leading-none md:text-3xl"], "Doodlebeast")));
        page.Column(["pointer-events-none absolute inset-x-0 bottom-0 items-center p-4 pb-6"], content: dock => dock.Column([Scrap, "pointer-events-auto w-full max-w-sm rotate-1 items-center gap-3 p-5 text-center"], content: card =>
        {
            card.Text(["font-heading text-4xl leading-none"], beast.Nature.Name);
            card.Text(["text-lg text-muted-foreground"], string.Join(", ", beast.Nature.Traits.Select(t => t.ToString().ToLowerInvariant())));
            card.Button([Button.PrimaryLg, "rounded-full px-7 text-lg"], "Take it to my meadow", icon: "door-open", href: $"/?bring={beast.Id}", rel: "external");
        }));
    });
}
