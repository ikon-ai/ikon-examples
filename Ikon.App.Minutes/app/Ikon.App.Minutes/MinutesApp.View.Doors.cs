/// <summary>Coming in, inviting others, and what is left of a call afterwards.</summary>
public partial class MinutesApp
{
    private const string PageMenuKey = "page";

    private void JoinDialog(UIView view)
    {
        var call = _call.Value;
        view.Dialog(["default", "w-[min(27rem,94vw)]"], key: "join", open: _isJoining.Value && !IsIn, onOpenChange: async isOpen => _isJoining.Value = isOpen, title: _present.Count > 0 ? "Join the call" : call.HasBeenHeld ? "Call again" : "Start a call", content: view =>
        {
            view.Column(["w-full gap-4 pt-1"], content: view =>
            {
                view.TextField(["default", "w-full bg-card"], label: "Your name", value: _nameDraft.Value, autoFocus: true, maxLength: LongestName, onValueChange: async v => _nameDraft.Value = v, onSubmit: async _ => await JoinAsync());

                view.Row(["w-full gap-3"], content: view =>
                {
                    view.Column(["min-w-0 flex-1"], content: view =>
                        view.Select(triggerStyle: ["default", "w-full bg-card"], label: "You speak", value: _speaks.Value, options: [.. Languages.All.Select(l => new SelectOption(l.Code, l.Name))], onValueChange: async v => _speaks.Value = v));
                    view.Column(["min-w-0 flex-1"], content: view =>
                        view.Select(triggerStyle: ["default", "w-full bg-card"], label: "Written in", value: call.Language, disabled: _present.Count > 0, options: [.. Languages.All.Select(l => new SelectOption(l.Code, l.Name))], onValueChange: async v => Change(c => c with { Language = v })));
                });

                view.Row(["w-full items-start gap-3 rounded-xl bg-muted p-3.5"], content: view =>
                {
                    view.Icon("ear", ["mt-0.5 size-5 shrink-0"]);
                    view.Text(["leading-snug text-pretty"], $"An AI listens to this call, writes down the words and puts the work on the table. The words and the table are kept for {Rules.DaysKept} days, sound and pictures are not. Anyone with the link can read them.");
                });

                view.Row(["w-full items-start gap-3 px-3.5 text-sm text-muted-foreground"], content: view =>
                {
                    view.Icon("shield-check", ["mt-0.5 size-5 shrink-0"]);
                    view.Text(["leading-snug text-pretty"], "Your voice goes to Deepgram, which keeps nothing. The words go to OpenAI, Google and Microsoft. None of them trains AI on it.");
                });

                if (_problem.Value is { } problem)
                {
                    view.Alert(problem, tone: SemanticTone.Error);
                }

                view.Row(["w-full items-center gap-2"], content: view =>
                {
                    var hasCamera = _camera.Value != null;
                    view.Button([Button.OutlineMd, "h-11 rounded-full"], hasCamera ? "Camera on" : "Camera off", icon: hasCamera ? "video" : "video-off", onClick: () => hasCamera ? CloseCameraAsync() : OpenCameraAsync());
                    view.Button([Button.PrimaryMd, MainButton, "grow justify-center"], "Join", disabled: _nameDraft.Value.Trim().Length == 0, disabledReason: "Write your name first", onClick: JoinAsync);
                });
            });
        });
    }

    private void InviteDialog(UIView view) =>
        view.Dialog(["default", "w-[min(27rem,94vw)]"], key: "invite-dialog", open: _isInviting.Value, onOpenChange: async isOpen => _isInviting.Value = isOpen, title: IsIn ? "Invite" : "Share this page", description: IsIn ? "The same link opens this page after the call." : $"Anyone with the link can read it until {KeptUntilDay}.", content: view =>
            view.Column(["w-full items-center gap-4 pt-1"], content: view =>
            {
                view.QR(["size-40"], value: CallLink, size: 160, alt: "The link of the call");
                view.CopyField(CallLink, style: ["w-full"], copyLabel: "Copy the link", clamp: true);
            }));

    private void PageMenu(UIView view, Scene scene) =>
        view.DropdownMenu(contentStyle: [Menu.Content], align: Align.End, key: "page-menu", open: _menu.Value == PageMenuKey, onOpenChange: async isOpen => _menu.Value = isOpen ? PageMenuKey : null,
            trigger: view => view.Button([QuietButton, "w-11 justify-center px-0"], icon: "ellipsis", ariaLabel: "More"),
            content: view =>
            {
                // The example is nobody's page, and "Start a call" is in front of it already
                if (!scene.IsExample)
                {
                    view.ActionButton([Menu.Item], action: ActionKind.DownloadFile, options: DownloadOf($"call-{scene.Call.StartedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.md", "text/markdown", Export.ToPage(scene.Call)), content: view => MenuLabel(view, "Download everything", "download"));
                    view.Link([Menu.Item, "no-underline"], href: app.JoinUrl(new { }), rel: "external", ariaLabel: "New call", content: view => MenuLabel(view, "New call", "video"));
                }

                foreach (var kept in _calls.Value.Where(c => c.Id != CallId))
                {
                    var at = kept.At.ToString("d MMMM, HH:mm", CultureInfo.InvariantCulture);
                    view.Link([Menu.Item, "no-underline"], key: kept.Id, href: app.JoinUrl(new { call = kept.Id }), rel: "external", ariaLabel: $"Your call on {at}", content: view => MenuLabel(view, at, "history"));
                }

                if (_calls.Value.Count > 0 || _name.Value != null)
                {
                    MenuRow(view, "Delete my data", "user-x", async () => _isForgetting.Value = true);
                }

                if (scene.CanChange)
                {
                    MenuRow(view, "Delete this page", "trash-2", async () => _isDeleting.Value = true);
                }
            });

    private void DeleteDialog(UIView view, Scene scene)
    {
        view.OnlyHumansAct(view =>
            view.AlertDialog(key: "forget", open: _isForgetting.Value, onOpenChange: async isOpen => _isForgetting.Value = isOpen, title: "Delete your data?", description: "Everything you said and your name are deleted from every call that is still kept. This can't be undone.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: ForgetMeAsync));

        if (scene.CanChange)
        {
            // An agent in the call may tidy the table, but deleting it for everybody is a person's decision
            view.OnlyHumansAct(view =>
                view.AlertDialog(key: "delete", open: _isDeleting.Value, onOpenChange: async isOpen => _isDeleting.Value = isOpen, title: "Delete this page?", description: "The table and the words are deleted for everybody.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeletePageAsync));
        }
    }

    /// <summary>Everything that was said, which people of the call can delete.</summary>
    private void ReadBack(UIView view, Scene scene)
    {
        var lines = scene.Call.Lines;
        view.Sheet(["default", "w-[min(28rem,100vw)] bg-card"], key: "transcript-sheet", open: _isReadingBack.Value, onOpenChange: async isOpen => _isReadingBack.Value = isOpen, title: "What was said", description: scene.Call.IsForgotten ? "The words from before were deleted." : $"Kept until {KeptUntilDay}.", content: view =>
        {
            view.ScrollArea(["default", "min-h-0 flex-1"], autoScroll: IsIn, autoScrollKey: lines.Count, content: view => view.Column(["w-full gap-4 py-2"], content: view =>
            {
                if (lines.Count == 0)
                {
                    view.EmptyState([EmptyState.RootSm], title: "Nobody has spoken yet", icon: "text");
                }

                foreach (var line in lines)
                {
                    Said(view, scene.Call, line);
                }
            }));

            if (scene.CanChange && lines.Count > 0)
            {
                view.AlertDialog(title: "Delete what was said?", description: "The words are deleted for everybody and can't be brought back. What is on the table stays.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: async () => ForgetWords(),
                    trigger: view => view.Button([Button.OutlineErrorMd, "mt-3 w-full rounded-full"], "Delete the words", icon: "trash-2"));
            }
        });
    }
}
