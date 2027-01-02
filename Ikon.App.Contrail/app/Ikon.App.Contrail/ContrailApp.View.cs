public partial class ContrailApp
{
    // Airmail: white paper with a slanted red and blue stripe along its upper edge
    private const string Letter = "pointer-events-auto rounded-lg bg-card bg-[repeating-linear-gradient(115deg,#D93A3F_0px,#D93A3F_14px,#FFFFFF_14px,#FFFFFF_22px,#2B3C8C_22px,#2B3C8C_36px,#FFFFFF_36px,#FFFFFF_44px)] bg-[length:100%_6px] bg-no-repeat text-card-foreground shadow-lg";
    private const string Talk = "h-[60px] min-w-44 gap-2.5 rounded-full bg-destructive px-6 text-xl font-medium text-white shadow-xl transition-transform active:scale-95 touch-none";
    private const string RoundButton = "size-11 shrink-0 rounded-full p-0 shadow-md";

    private readonly ClientReactive<bool> _isSettings = new(false);
    private readonly ClientReactive<bool> _isInviting = new(false);

    /// <summary>The pilot whose name or trail was pressed.</summary>
    private readonly ClientReactive<int?> _picked = new(null);

    /// <summary>There is somebody whom this person hides.</summary>
    private readonly ClientReactive<bool> _hides = new(false);
    private readonly ClientReactive<bool> _isTyping = new(false);
    private readonly ClientReactive<string> _typed = new("");

    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-[#B9C4E4] text-foreground select-none"], content: view =>
        {
            if (_flight.Value is not { } flight)
            {
                return;
            }

            var isMenuOpen = _isSettings.Value || _isInviting.Value || _kept.Value != null;
            view.SkyView(ReactiveScope.ClientId, flight.Placing, flight.Start, _people.Value.Select(p => (p.Id, p.Name, p.Color, p.IsComputer, _hidden.Value.Contains(p.Id))), !InOwnSky, flight.Job == JobKind.Whales, isMenuOpen, !_isMuted.Value, _caption.Value is { IsMe: false }, onOpen: PageOpenAsync, onPhoto: async () => WithMe(p => _sky.Photograph(p, Now)), onPick: async id => _picked.Value = id);

            view.Row(["pointer-events-none absolute inset-x-0 top-0 items-start justify-between gap-3 p-3 md:p-5"], key: "top", content: view =>
            {
                view.Column(["w-60 max-w-[calc(100vw-9.5rem)] gap-2"], key: "left", content: view =>
                {
                    JobLetter(view, flight);
                    PickedLetter(view);
                });
                view.Row(["pointer-events-auto gap-2"], key: "buttons", content: view =>
                {
                    view.Button([Button.SecondaryMd, RoundButton], icon: "user-plus", ariaLabel: "Fly together", onClick: async () => _isInviting.Value = true);
                    view.Button([Button.SecondaryMd, RoundButton], icon: "settings", ariaLabel: "Settings", onClick: async () =>
                    {
                        _nameDraft.Value = flight.Name;
                        _nameTrouble.Value = null;
                        _isErased.Value = false;
                        _isSettings.Value = true;
                    });
                });
            });

            view.Column(["pointer-events-none absolute inset-x-0 bottom-0 items-center gap-3 px-3 pb-4 md:pb-6"], key: "radio", content: view => Radio(view));

            if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-24 mx-auto max-w-md"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            KeptDialog(view);
            InviteDialog(view);
            SettingsDialog(view);
        });
    }

    // ---------- the radio ----------

    private void Radio(UIView view)
    {
        if (_caption.Value is { } caption)
        {
            view.Row([Letter, "max-w-[min(34rem,100%)] items-center gap-2.5 px-4 pb-2.5 pt-3.5"], key: "caption", content: view =>
            {
                // The light of the radio: somebody else is on the air
                if (!caption.IsMe)
                {
                    view.Box(["size-2.5 shrink-0 rounded-full bg-destructive animate-pulse"], key: "light");
                }

                view.Text(["text-lg leading-snug text-pretty"], caption.IsMe ? $"You: {caption.Text}" : $"{caption.Speaker}: {caption.Text}");
            });
        }

        if (_isTyping.Value)
        {
            view.Row([Letter, "w-full max-w-md items-center gap-2 p-2 pt-3"], key: "typing", content: view =>
            {
                view.TextField(["default", "flex-1"], bind: _typed, ariaLabel: "Write to the tower", placeholder: "Tower, I'm lost", maxLength: LongestCall, autoFocus: true, onSubmit: async words => await TypeAsync(words), clearOnSubmit: true);
                view.Button([Button.PrimaryMd, "size-11 shrink-0 rounded-full p-0"], icon: "send", ariaLabel: "Send", onClick: async () => await TypeAsync(_typed.Value));
            });
        }

        view.Row(["pointer-events-auto items-center gap-3"], key: "talk", content: view =>
        {
            view.Button([Button.SecondaryMd, RoundButton], icon: "keyboard", ariaLabel: "Write to the tower", onClick: async () => _isTyping.Value = !_isTyping.Value);
            view.PushToTalkButton(["default", MicButton.States, Talk], key: "ptt", text: "Hold to talk", spaceToTalk: true,
                onCaptureStart: async _ => Hold(ReactiveScope.ClientId, true),
                onCaptureStop: async _ => Hold(ReactiveScope.ClientId, false),
                onPermissionChanged: async args =>
                {
                    if (args.State != MediaPermissionState.Granted)
                    {
                        _isTyping.Value = true;
                    }
                });
            view.Button([Button.SecondaryMd, RoundButton], icon: "image", ariaLabel: "Keep my drawing", disabled: _isKeeping.Value, onClick: KeepDrawingAsync);
        });
    }

    private async Task TypeAsync(string words)
    {
        _typed.Value = "";
        _isTyping.Value = false;
        await CallAsync(ReactiveScope.ClientId, words);
    }

    // ---------- another pilot ----------

    private void PickedLetter(UIView view)
    {
        if (_picked.Value is not { } id || _people.Value.FirstOrDefault(p => p.Id == id) is not { IsComputer: false } person || _hidden.Value.Contains(id))
        {
            return;
        }

        view.Column([Letter, "gap-2 p-3.5 pt-4"], key: "picked", content: view =>
        {
            view.Row(["items-center justify-between gap-2"], content: view =>
            {
                view.Text(["min-w-0 truncate text-lg font-medium leading-tight"], person.Name);
                view.Button([Button.GhostSm, "-my-2 -mr-2 size-11 shrink-0 rounded-full p-0"], icon: "x", ariaLabel: "Close", onClick: async () => _picked.Value = null);
            });
            view.Button([Button.SecondaryMd, "rounded-full"], "Hide this pilot", onClick: async () => Hide(id));
        });
    }

    // ---------- the job ----------

    private void JobLetter(UIView view, Flight flight)
    {
        if (flight.Offer is { } offer)
        {
            view.Column([Letter, "gap-2.5 p-3.5 pt-4"], key: "offer", content: view =>
            {
                view.Text(["text-lg font-medium leading-tight"], Title(offer));
                view.Row(["gap-2"], content: view =>
                {
                    view.Button([Button.PrimaryMd, "flex-1 rounded-full"], "Yes", onClick: async () => Choose($"job {offer.ToString().ToLowerInvariant()}"));
                    view.Button([Button.SecondaryMd, "flex-1 rounded-full"], "No", onClick: async () => Choose("no job"));
                });
            });
            return;
        }

        if (flight.Job is { } job)
        {
            view.Column([Letter, "gap-1 p-3.5 pt-4"], key: "job", content: view =>
            {
                view.Text(["text-lg font-medium leading-tight"], Title(job));
                view.Text(["text-base leading-snug text-muted-foreground"], Todo(job, flight.Left));

                if (flight.Crew.Count > 0)
                {
                    view.Text(["text-base"], $"With {string.Join(", ", flight.Crew)}");
                }
            });
        }
    }

    private static string Title(JobKind job) => job switch
    {
        JobKind.Balloon => "Find the lost balloon",
        JobKind.Whales => "Photograph the whales",
        JobKind.Post => "Drop the post before dark",
        JobKind.Doctor => "Fly the doctor to Tern",
        _ => "Draw a ring for a wedding",
    };

    private static string Todo(JobKind job, IReadOnlyList<string> left) => job switch
    {
        JobKind.Balloon => "Fly up close to the balloon",
        JobKind.Whales => "Fly low and close to the whales",
        JobKind.Post => $"Fly low over {string.Join(", ", left.Select(t => char.ToUpperInvariant(t[0]) + t[1..]))}",
        JobKind.Doctor => left.Contains("linnet") ? "Land at Linnet, she is waiting" : "Land at Tern",
        _ => "Once around the castle, trail on",
    };

    // ---------- dialogs ----------

    private void KeptDialog(UIView view)
    {
        var kept = _kept.Value;
        view.Dialog(contentStyle: ["default", "max-w-2xl"], title: kept?.Title ?? "Drawing", description: kept == null ? "" : $"Drawn in the sky by {kept.Name}", open: kept != null, onOpenChange: async open => _kept.Value = open ? _kept.Value : null, content: view =>
        {
            if (kept != null)
            {
                view.Column(["gap-3"], content: view =>
                {
                    view.Image(["w-full rounded-md aspect-[8/5] object-cover"], data: kept.Picture, mimeType: "image/jpeg", alt: kept.Title);

                    if (!InOwnSky)
                    {
                        view.Switch(value: kept.MayHang, label: "Others may find this drawing in tomorrow's sky", key: "hang", onValueChange: async on => await LetHangAsync(kept, on));
                    }

                    view.CopyField(app.JoinUrl(new { drawing = kept.Id }), label: "Whoever opens this link sees the drawing in their sky", style: ["default", "w-full"]);
                });
            }
        });
    }

    private void InviteDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "Fly together", description: "", open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, content: view =>
            view.Column(["items-stretch gap-4"], content: view =>
            {
                var here = InOwnSky ? app.JoinUrl(new { sky = app.SessionIdentity.Sky, with = ReactiveScope.ClientId }) : app.JoinUrl(new { with = ReactiveScope.ClientId });
                view.Box(["self-center rounded-md bg-white p-2"], content: view => view.QR(["size-44"], value: here, size: 176, alt: "Join beside me"));
                view.CopyField(here, label: "Whoever opens this link starts beside you", style: ["default", "w-full"]);

                if (!InOwnSky)
                {
                    view.Button([Button.PrimaryMd, "rounded-full"], "Open a sky only for friends", onClick: async () => await ClientFunctions.NavigateToAsync(app.JoinUrl(new { sky = RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyz23456789", 10) })));
                }
            }));

    private void SettingsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "Settings", description: "", open: _isSettings.Value, onOpenChange: async open => _isSettings.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.TextField(["default"], bind: _nameDraft, label: "Your name on the radio", maxLength: Callsign.LongestName, onSubmit: async _ => await RenameAsync(), clearOnSubmit: false, onBlur: RenameAsync);

                if (_nameTrouble.Value is { } trouble)
                {
                    view.Text(["block text-sm text-destructive"], trouble, key: "trouble");
                }

                view.Switch(value: !_isMuted.Value, label: "Sound", key: "sound", onValueChange: async on => await MuteAsync(!on));
                view.Column(["gap-1.5 text-base"], key: "keys", content: view =>
                {
                    foreach (var (key, what) in new[] { ("Arrows", "fly"), ("E and Q", "faster and slower"), ("Space", "hold to talk"), ("T", "trail on or off"), ("F", "wave with the wings") })
                    {
                        view.Row(["gap-3"], key: key, content: view =>
                        {
                            view.Text(["w-20 shrink-0 font-medium"], key);
                            view.Text([], what);
                        });
                    }
                });

                if (_hides.Value)
                {
                    view.Button([Button.SecondaryMd, "self-start rounded-full"], "Show hidden pilots again", key: "show", onClick: ShowAllAsync);
                }

                view.Text(["block text-sm text-muted-foreground"], $"The controller is an AI voice, and pilots marked \"computer\" are flown by the app. {(InOwnSky ? "Names and kept drawings are checked by an AI. " : "Names, drawings and trails are checked by an AI. ")}Groq turns what you say into text, and Google's AI writes the answer and reads the radio's words aloud. The app does not keep it. Your name, language, sound setting, counts of landings and jobs, and the drawings you keep are stored, until nobody has used them for {Album.KeepsUnused.Days} days. {(InOwnSky ? "Your drawings hang only for those who have their link." : "Others find a drawing only if you allow it or send its link.")}");
                DeleteMyData(view);
                view.Text(["block text-sm text-muted-foreground"], "Drawn with three.js, MIT License. Letters: Jost by Owen Earl, SIL Open Font License.");
            }));

    private void DeleteMyData(UIView view)
    {
        if (_isErased.Value)
        {
            view.Text(["block text-base"], "Your data is deleted.", key: "erased");
            return;
        }

        view.OnlyHumansCan(what: "delete data", content: view => view.AlertDialog(
            trigger: view => view.Button([Button.SecondaryMd, "self-start rounded-full"], "Delete my data"),
            overlayStyle: [AlertDialog.Overlay], contentStyle: [AlertDialog.Content],
            title: "Delete your data?", titleStyle: [AlertDialog.Title],
            description: "This deletes your name, your counts of landings and jobs and your kept drawings now, and removes your lines from other people's drawings. Today's limits stay as they are. This can't be undone.", descriptionStyle: [AlertDialog.Description],
            footerStyle: [AlertDialog.Footer], cancelLabel: "Keep it", cancelStyle: [AlertDialog.Cancel], actionLabel: "Delete", actionStyle: [Button.ErrorMd],
            onAction: DeleteMyDataAsync));
    }
}
