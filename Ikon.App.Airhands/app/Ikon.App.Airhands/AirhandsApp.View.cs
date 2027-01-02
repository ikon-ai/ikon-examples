public partial class AirhandsApp
{
    /// <summary>What writes down what people say into the microphone. Its company keeps nothing of it.</summary>
    private const SpeechRecognizerModel Ears = SpeechRecognizerModel.WhisperLarge3Turbo;

    private const string Pill = "h-10 shrink-0 rounded-full whitespace-nowrap";

    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            if (_shop.Value is not { } shop)
            {
                return;
            }

            var isMenuOpen = _isInviting.Value || _isAbout.Value || _isForgetting.Value || _isDeleting.Value;
            view.ShowWorkshop(shop with { IsMenuOpen = isMenuOpen }, TellAsync);
            Top(view, shop);

            switch (shop.Scene)
            {
                case "bench" when shop.Stage == "none":
                    Bench(view);
                    break;

                case "results":
                    Results(view, shop);
                    break;

                case "shelf":
                    Shelf(view, shop);
                    break;

                case "piece":
                    PickedPiece(view, shop);
                    break;

                case "visit":
                    Visit(view, shop);
                    break;
            }

            if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-20 mx-auto max-w-md"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            InviteDialog(view);
            AboutDialog(view);
            ForgetDialog(view);
            DeleteDialog(view, shop);
        });
    }

    private void Top(UIView view, AirhandsNodes.Workshop shop)
    {
        var isAway = shop.Scene is "shelf" or "piece";
        view.Row(["absolute inset-x-0 top-0 items-start justify-between gap-3 p-4 md:p-6 pointer-events-none"], key: "top", content: view =>
        {
            view.Row(["items-center gap-2 pointer-events-auto"], content: view =>
            {
                if (isAway)
                {
                    RoundButton(view, "arrow-left", shop.Scene == "piece" ? "Back to the shelf" : "Back to the bench", BackAsync);
                }

                view.Heading(["font-heading text-xl md:text-3xl font-semibold leading-none tracking-tight text-foreground"], text: isAway ? "Your shelf" : "Airhands", level: 1);

                if (!isAway)
                {
                    RoundButton(view, "info", "About Airhands", async () => _isAbout.Value = true);
                }
            });

            if (shop.Scene is "bench" or "results")
            {
                view.Row(["items-center justify-end gap-2 pointer-events-auto"], content: view =>
                {
                    view.Row(["items-center gap-1 max-md:hidden"], key: "people", content: view =>
                    {
                        foreach (var seat in shop.People.Take(Studio.Seats))
                        {
                            view.Row(["h-9 items-center gap-2 rounded-full bg-card/80 px-3"], key: $"seat-{seat}", content: view =>
                            {
                                view.Box([$"size-3 shrink-0 rounded-full bg-[{Words.HexOf(seat)}]"]);
                                view.Text(["text-sm"], seat == shop.Me ? "You" : Words.NameOf(seat));
                            });
                        }
                    });

                    if (shop.Stage == "none")
                    {
                        view.Button([Button.SecondaryMd, Pill, "max-md:px-3"], "Invite", icon: "users", onClick: InviteAsync);
                        RoundButton(view, "gem", "Your shelf", OpenShelfAsync);
                    }

                    RoundButton(view, shop.IsMuted ? "volume-x" : "volume-2", shop.IsMuted ? "Turn Wick's voice on" : "Turn Wick's voice off", () => MuteAsync(!shop.IsMuted));
                });
            }
        });
    }

    private static void RoundButton(UIView view, string icon, string label, Func<Task> onClick) =>
        view.Button([Button.SecondaryMd, "size-10 shrink-0 rounded-full p-0"], icon: icon, ariaLabel: label, key: icon, onClick: onClick);

    private void Bench(UIView view)
    {
        var isGlazing = StudioOf(ReactiveScope.ClientId).IsGlazing;
        view.Column(["absolute inset-x-0 bottom-0 mx-auto w-full max-w-xl gap-2 px-3 pb-3 md:pb-6 pointer-events-none"], key: "bench", content: view =>
        {
            view.Row(["items-center justify-center gap-2 pointer-events-auto"], content: view =>
            {
                view.Button([Button.SecondarySm, Pill], "Keep", icon: "gem", onClick: KeepBenchAsync);
                view.Button([Button.SecondarySm, Pill], "New lump", icon: "rotate-ccw", onClick: StartAgainAsync);
                view.Button([Button.SecondarySm, Pill], "Challenge", icon: "timer", onClick: ChallengeAsync);
            });
            view.Composer(["default", "rounded-3xl border-0 bg-card pointer-events-auto"], key: "say", placeholder: isGlazing ? "Wick is choosing colours" : "Say what it is", ariaLabel: "Say what it is, or what it should look like", busy: isGlazing, maxRows: 2, spaceToTalk: false,
                onSubmit: SayAsync, onTalk: _isTalkedOut.Value ? null : TalkAsync, talkModel: Ears);
        });
    }

    private void Results(UIView view, AirhandsNodes.Workshop shop) =>
        view.Row(["absolute inset-x-0 bottom-0 items-center justify-center gap-2 px-3 pb-4 md:pb-8"], key: "results", content: view =>
        {
            if (shop.Exhibits.Any(e => e.Color == shop.Me))
            {
                view.Button([Button.SecondaryMd, Pill], "Keep mine", icon: "gem", onClick: KeepMineAsync);
            }

            view.Button([Button.PrimaryMd, Pill], "Back to the bench", onClick: EndRoundAsync);
        });

    private static void Shelf(UIView view, AirhandsNodes.Workshop shop)
    {
        if (shop.Exhibits.Count == 0)
        {
            view.Box(["absolute inset-0 flex items-center justify-center p-6 pointer-events-none"], key: "empty", content: view =>
                view.EmptyState(title: "No pieces yet", description: "Press Keep under the glass to put a piece on your shelf."));
        }
    }

    private void PickedPiece(UIView view, AirhandsNodes.Workshop shop)
    {
        if (shop.Exhibits.FirstOrDefault() is not { } piece)
        {
            return;
        }

        view.Column(["absolute inset-x-0 bottom-0 mx-auto w-full max-w-md items-center gap-3 px-4 pb-4 md:pb-8"], key: "piece", content: view =>
        {
            view.CopyField(app.JoinUrl(new { piece = piece.Key }), label: "Link to this piece on its turntable", style: ["default", "w-full"]);
            view.Row(["items-center justify-center gap-2"], content: view =>
            {
                view.Button([Button.SecondaryMd, Pill], "Shape it again", icon: "hand", onClick: ShapeAgainAsync);
                view.Button([Button.OutlineErrorMd, Pill], "Delete", icon: "trash-2", onClick: async () => _isDeleting.Value = true);
            });
        });
    }

    private void Visit(UIView view, AirhandsNodes.Workshop shop) =>
        view.Column(["absolute inset-x-0 bottom-0 items-center gap-3 px-4 pb-6 md:pb-10"], key: "visit", content: view =>
        {
            view.Text(["text-sm text-muted-foreground"], "Shaped by hand in the air");
            view.Button([Button.PrimaryLg, Pill, "h-12 px-7"], "Make your own", onClick: MakeOwnAsync);
        });

    private void InviteDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "Shape it together", description: "Friends who open this link put their hands on the same lump.", open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, content: view =>
        {
            var link = app.JoinUrl(new { room = app.SessionIdentity.Room });
            view.Column(["items-center gap-4"], content: view =>
            {
                view.Box(["rounded-2xl bg-white p-3"], content: view => view.QR(["size-48"], value: link, size: 192, alt: "Join with a phone"));
                view.CopyField(link, label: "Link to this workshop", style: ["default", "w-full"]);
            });
        });

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "About Airhands", description: "Soft glass that you shape with your bare hands.", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(["block"], "The camera picture is read on your own device and goes nowhere else. The others only see gloves where your hands are.");
                view.Text(["block"], "What you say to Wick goes to an AI at Google, which chooses the colours. Airhands doesn't keep your words, and Google doesn't train on them. Google keeps a request for up to 90 days if its abuse filter flags it. The pieces you keep are saved so that you can share them. A piece nobody has looked at for 90 days is deleted.");
                view.Button([Button.OutlineErrorSm, "w-fit rounded-full"], "Delete my data", onClick: async () =>
                {
                    _isAbout.Value = false;
                    _isForgetting.Value = true;
                });
                view.Text(["block text-muted-foreground"], "Finds the hands: MediaPipe and its hand model by Google, Apache License 2.0. Draws the glass: three.js, MIT License. Lettering: Unbounded and Outfit, SIL Open Font License.");
            }));

    private void ForgetDialog(UIView view) =>
        view.AlertDialog(open: _isForgetting.Value, onOpenChange: async open => _isForgetting.Value = open, title: "Delete your data?", description: "Every piece on your shelf is deleted, and links to them stop working. This can't be undone.",
            cancelLabel: "Keep it", actionLabel: "Delete", actionStyle: [Button.ErrorMd], onAction: ForgetMeAsync);

    private void DeleteDialog(UIView view, AirhandsNodes.Workshop shop) =>
        view.AlertDialog(open: _isDeleting.Value, onOpenChange: async open => _isDeleting.Value = open, title: $"Delete {shop.Exhibits.FirstOrDefault()?.Label ?? "this piece"}?", description: "Its link stops working. This can't be undone.",
            cancelLabel: "Keep it", actionLabel: "Delete", actionStyle: [Button.ErrorMd], onAction: DeletePickedAsync);
}
