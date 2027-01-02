public partial class ReframeApp
{
    private void Render(UIView view)
    {
        var film = OpenFilm;

        view.Column(["h-screen w-full bg-background text-foreground"], content: view =>
        {
            RenderHeader(view, film);

            view.ScrollArea(rootStyle: ["flex-1 min-h-0"], content: view =>
            {
                view.Column(["w-full max-w-6xl mx-auto px-4 lg:px-8 pb-8 gap-5"], content: view =>
                {
                    view.Text(["text-xs text-muted-foreground"], text: WhereItGoes);

                    if (_error.Value.Length > 0)
                    {
                        view.Alert(tone: SemanticTone.Info, title: _error.Value, onDismiss: async () => _error.Value = "");
                    }

                    view.FileUploadZone(["w-full flex flex-col gap-5 rounded-xl"], activeStyle: ["ring-2 ring-primary"],
                        accept: ["video/*"], maxFileSize: Limits.MaxUploadBytes, onValidationError: UploadRefusedAsync,
                        onUploadStart: UploadStartAsync, onUploadComplete: UploadCompleteAsync,
                        content: view => RenderFilm(view, film));
                });
            });
        });
    }

    private void RenderHeader(UIView view, Film film)
    {
        view.Row(["w-full max-w-6xl mx-auto px-4 lg:px-8 py-4 items-center justify-between gap-3"], content: view =>
        {
            view.Heading(["text-xl font-semibold tracking-tight"], text: "Reframe", level: 1);

            view.Row(["items-center gap-2 min-w-0"], content: view =>
            {
                if (Films.Count > 1)
                {
                    view.Select(["default", "w-36 sm:w-56"], value: film.Id, ariaLabel: "Video",
                        options: Films.Select(option => new SelectOption(option.Id, option.Title)).ToList(),
                        onValueChange: OpenAsync);
                }

                view.FileUpload([Button.OutlineMd, "gap-2"], accept: ["video/*"], maxFileSize: Limits.MaxUploadBytes,
                    onValidationError: UploadRefusedAsync,
                    onUploadStart: UploadStartAsync, onUploadComplete: UploadCompleteAsync,
                    content: view =>
                    {
                        view.Icon([Icon.Default], name: "upload");
                        view.Text(text: "Your video");
                    });

                RenderAbout(view);
            });
        });
    }

    private void RenderFilm(UIView view, Film film)
    {
        if (film.State == VideoState.Failed)
        {
            view.EmptyState("This video could not be opened", description: "Try an MP4, MOV or WebM.", icon: "film",
                action: view => view.OnlyHumansAct(view => view.Button([Button.OutlineMd], text: "Remove", onClick: () => DeleteAsync(film))));
            return;
        }

        if (film.State == VideoState.Reading || !_urls.Value.TryGetValue(film.SourcePath, out string? url))
        {
            RenderWorking(view, "Reading the video", film);
            return;
        }

        var shape = Shape.Of(film.Shape);
        var window = Crop.WindowFor(film.Width, film.Height, shape, film.Zoom, film.Cross);
        view.CropPlayer(url, film, window, shape, async args => ApplyWindowChange(film, args.Value));

        if (film.State == VideoState.FindingSubject)
        {
            RenderWorking(view, "Finding the subject in every scene", film);
            return;
        }

        RenderControls(view, film);

        if (film.IsSample)
        {
            view.Text(["text-xs text-muted-foreground"], content: view =>
            {
                view.Text(text: "Film: ");
                view.Link(["text-muted-foreground underline"], text: "Big Buck Bunny", href: "https://peach.blender.org", target: "_blank");
                view.Text(text: ", Blender Foundation, ");
                view.Link(["text-muted-foreground underline"], text: "CC BY 3.0", href: "https://creativecommons.org/licenses/by/3.0/", target: "_blank");
            });
        }
    }

    private void RenderWorking(UIView view, string text, Film film)
    {
        view.Row(["items-center justify-center gap-3 py-4 text-sm text-muted-foreground"], content: view =>
        {
            view.Spinner(size: SpinnerSize.Sm);
            view.Text(text: text);

            if (!film.IsSample)
            {
                RenderDelete(view, film);
            }
        });
    }

    private void RenderDelete(UIView view, Film film) =>
        view.OnlyHumansAct(view => view.AlertDialog(title: $"Delete {film.Title}?", description: "This deletes the video and its export for good.",
            cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: () => DeleteAsync(film), key: $"delete-{film.Id}",
            trigger: view => view.Button([Button.GhostMd], ariaLabel: "Delete video", icon: "trash-2")));

    private const string WhereItGoes =
        "Your videos are private to you. To find the subject, still frames go to Anthropic's Claude, which does not train on them.";

    private void RenderAbout(UIView view) =>
        view.Dialog(title: "About Reframe", key: "about",
            trigger: view => view.Button([Button.GhostMd], ariaLabel: "About Reframe", icon: "info"),
            content: view => view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(text: "Reframe crops a video to another shape and keeps the subject in the picture. Nothing in the picture is changed.");
                view.Text(text: "Your videos, exports and crops are stored by IKON and only you can open them. Nobody else sees them, and there is no way to share them from here.");
                view.Text(text: "To find the subject, up to 80 still frames of a video, without its sound, go to Anthropic's Claude. Anthropic keeps them for up to 30 days, or up to two years if its safety systems flag them, and does not train on them.");
                view.Text(text: $"A video is deleted when you delete it, or {Limits.DaysKept} days after you last opened Reframe.");
                view.Text(["text-muted-foreground"], text: $"Each day you can add {Limits.Most(Costly.Upload)} videos, look for the subject {Limits.Most(Costly.Search)} times and export {Limits.Most(Costly.Export)} times, and keep {Limits.MostKept} videos here.");
                view.OnlyHumansAct(view => view.AlertDialog(title: "Delete your data?", description: "Your videos, exports and crops are deleted for good.",
                    cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync, key: "erase",
                    trigger: view => view.Button([Button.OutlineErrorSm], text: "Delete my data")));
            }));

    private void RenderControls(UIView view, Film film)
    {
        view.Row(["flex-wrap items-center justify-between gap-3"], content: view =>
        {
            view.ToggleGroupSingle([ToggleGroup.Root], value: film.Shape, ariaLabel: "Shape",
                onValueChange: async id =>
                {
                    if (id != film.Shape && id.Length > 0)
                    {
                        await ChangeShapeAsync(film, id);
                    }
                },
                content: group =>
                {
                    foreach (var shape in Shape.All)
                    {
                        group.ToggleGroupItem([ToggleGroup.Item, "h-10 px-3 tabular-nums data-[state=on]:bg-muted data-[state=on]:text-foreground"], value: shape.Id, content: v => v.Text(text: shape.Id));
                    }
                });

            view.Row(["items-center gap-2 flex-wrap"], content: view =>
            {
                view.Button([Button.GhostMd], text: "Undo", icon: "undo-2", disabled: UndoStep(film) is null, onClick: () => Undo(film));
                view.Button([Button.GhostMd], text: "Find subject", icon: "sparkles", onClick: () => FindSubjectAgainAsync(film, film.Shape));

                if (!film.IsSample)
                {
                    RenderDelete(view, film);
                }

                if (film.Exported && _urls.Value.TryGetValue(ExportPath(film), out string? url))
                {
                    view.Link([Button.PrimaryMd], text: "Download", href: url, target: "_blank", icon: "download");
                }
                else
                {
                    view.Button([Button.PrimaryMd], text: _exporting.Value ? "Exporting" : "Export", disabled: _exporting.Value,
                        onClick: () => ExportAsync(film));
                }
            });
        });
    }
}
