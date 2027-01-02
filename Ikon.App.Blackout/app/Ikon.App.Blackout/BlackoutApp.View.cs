/// <summary>What C# draws around the stage: the buttons in the corner, the button to talk, and the dialogs. The stage itself is frontend-node/src/lib/blackout.</summary>
public partial class BlackoutApp
{
    private const string RoundButton = "pointer-events-auto size-11 rounded-full border border-border bg-card p-0 text-foreground shadow-md hover:bg-muted";

    private static readonly ClientAudioCaptureOptions Microphone = new() { AutoGainControl = true, EchoCancellation = true, NoiseSuppression = true };

    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isSettings = new(false);

    // Whether a game is on for this page, which decides whether the intercom can be talked to
    [ServerOnly]
    private readonly ClientReactive<bool> _isPlaying = new(false);

    private void Render(UIView view) =>
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground select-none"], content: view =>
        {
            if (_view.Value is not { Length: > 0 } state)
            {
                return;
            }

            var record = _record.Value;
            view.Blackout(state, record?.Escapes ?? 0, record?.Best ?? 0, _problem.Value, _isTyping.Value || _isInviting.Value || _isSettings.Value, ActAsync);
            TopButtons(view);

            if (_isPlaying.Value)
            {
                Talk(view);
            }

            if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-16 z-30 mx-auto max-w-md"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Warning, onDismiss: async () => _problem.Value = null));
            }

            InviteDialog(view);
            SettingsDialog(view);
        });

    private void TopButtons(UIView view) =>
        view.Row(["pointer-events-none absolute right-3 top-2 z-20 gap-2"], key: "menu", content: view =>
        {
            if (InRoom || !_isPlaying.Value)
            {
                view.Button([Button.SecondaryMd, RoundButton], key: "invite", icon: "users", ariaLabel: "Play with friends", tooltip: "Play with friends", onClick: async () => _isInviting.Value = true);
            }

            view.Button([Button.SecondaryMd, RoundButton], key: "settings", icon: "settings", ariaLabel: "Settings", tooltip: "Settings", onClick: async () => _isSettings.Value = true);
        });

    /// <summary>Hold the button and talk to the voice on the intercom, or type.</summary>
    private void Talk(UIView view)
    {
        view.Row(["absolute bottom-3 left-3 z-20 w-[calc(100%-24px)] items-center gap-2 lg:left-auto lg:right-5 lg:bottom-4 lg:w-[360px]"], key: "talk-row", content: view =>
        {
            view.PushToTalkButton(["default", MicButton.States, "h-12 min-w-0 flex-1 rounded-md border border-[#FF4B3A] bg-[#1A0D0C] px-4 font-heading text-base tracking-wide text-[#FF8A7C] hover:bg-[#2A1210] active:translate-y-px"],
                key: "talk", text: "Hold to talk", permissionText: "Turn on the mic", permissionDeniedText: "Mic is blocked", holdReleaseDelayMs: 300, audioOptions: Microphone);
            view.Button([Button.SecondaryMd, "size-12 shrink-0 rounded-md border border-border bg-card p-0"], key: "type", icon: _isTyping.Value ? "x" : "keyboard", ariaLabel: _isTyping.Value ? "Close the keyboard" : "Type to the intercom",
                onClick: async () => _isTyping.Value = !_isTyping.Value);
        });

        if (_isTyping.Value)
        {
            view.Box(["absolute bottom-[68px] left-3 z-20 w-[calc(100%-24px)] lg:left-auto lg:right-5 lg:bottom-[72px] lg:w-[360px]"], key: "typing", content: view =>
                view.TextField(["default", "h-12 rounded-md bg-card text-base shadow-lg"], key: "words", placeholder: "Say something to the intercom", ariaLabel: "What you say to the intercom", maxLength: LongestSaid, clearOnSubmit: true, autoFocus: true,
                    onSubmit: TypeAsync));
        }
    }

    private string RoomLink => app.JoinUrl(new { room = app.SessionIdentity.Room });

    private void InviteDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "Play with friends", description: "", open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                if (InRoom)
                {
                    view.CopyField(RoomLink, label: "Whoever opens this link is in the dark with you. Each of you gets different clues.", style: ["default", "w-full"]);
                    view.Box(["self-center rounded-md bg-white p-3"], content: view => view.QR(["size-44"], value: RoomLink, size: 176, alt: "Link to this room"));
                    view.Text(["text-sm text-muted-foreground"], $"A room holds {app.MaxClients} phones. One more would land in a room of its own.");
                    return;
                }

                view.Text(["text-base text-muted-foreground"], "Open a room and send its link to the people sitting with you. Each phone gets different clues, so you have to talk.");
                view.Button([Button.PrimaryLg, "h-14 w-full font-heading text-lg tracking-wide"], "Open a room", key: "room", icon: "link", onClick: () => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewRoom() })));
            }));

    private void SettingsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md max-h-[88dvh] overflow-y-auto"], title: "Settings", description: "", open: _isSettings.Value, onOpenChange: async open => _isSettings.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Switch(value: !_isMuted.Value, label: "The voice on the intercom", key: "voice", onValueChange: async on => await MuteAsync(!on));

                if (_isPlaying.Value)
                {
                    var whyNot = NoGiveUp;
                    view.Button([Button.OutlineMd, "self-start"], "Give up", key: "giveup", disabled: whyNot != null, disabledReason: whyNot, onClick: async () =>
                    {
                        _isSettings.Value = false;
                        GiveUp();
                    });

                    if (whyNot != null)
                    {
                        view.Text(["text-sm text-muted-foreground"], whyNot);
                    }
                }

                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "Photos of your room, and the picture of each scan, go to an AI from Anthropic that runs at Amazon in the EU or the United States. It keeps nothing of them and trains on nothing. This app keeps no picture either: each is dropped as soon as the AI has answered, and no other player ever sees one.");
                    view.Text(["block"], "The AI says which things from a fixed list are in the room, their colour, material and size, where they are, and a word or two about each. OpenAI checks those words before anybody reads them, and keeps nothing. Take your photos without people in them if you can.");
                    view.Text(["block"], "When you hold the button, Deepgram turns your voice into words. It keeps neither the sound nor the words. What you say or type goes as text to the same AI from Anthropic, which answers as the voice. OpenAI checks each answer before it is said. The voice speaks with an AI voice from Microsoft, which keeps none of its lines.");
                    view.Text(["block"], "Each time you get out, this app keeps the date, the time left, whether it was your own room, how many people played and how many mistakes were made, until you delete your data or have not been here for 90 days. It also keeps how much you used each day for two days, even when you delete your data.");
                    view.Text(["block"], "Fonts: Saira Stencil One by Omnibus-Type and Barlow by Jeremy Tribby, SIL Open Font License.");
                });
                view.AlertDialog(title: "Delete your data?", description: "The app deletes your list of escapes. This can't be undone.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));

    private string? NoGiveUp
    {
        get
        {
            if (!_seats.TryGetValue(ReactiveScope.ClientId, out var table))
            {
                return "No game is on.";
            }

            var people = People(table).Length;

            lock (table.Gate)
            {
                return WhyNotGiveUp(table, ReactiveScope.UserId, people);
            }
        }
    }
}
