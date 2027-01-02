/// <summary>The page: the machine, and beside it the one conversation that begins as a chat and may become a call.</summary>
public partial class AlongsideApp
{
    private const string Round = "rounded-full";
    private const string Quiet = "rounded-full bg-muted text-foreground hover:bg-border";

    private static readonly IReadOnlyList<(Trouble Trouble, string Says)> Troubles =
    [
        (Trouble.Stone, "It screams"),
        (Trouble.Dry, "Nothing comes out"),
        (Trouble.Cold, "The coffee is cold"),
        (Trouble.Pump, "It only hums"),
    ];

    private readonly ClientReactive<bool> _isAbout = new(false);

    private void Render(IView root) => root.Column(["relative h-dvh w-full bg-background text-foreground lg:flex-row landscape:flex-row"], content: page =>
    {
        page.Column(["relative min-h-0 min-w-0 flex-[4] lg:flex-1 landscape:flex-1"], content: RenderMachine);
        page.Column(["min-h-0 flex-[6] gap-3 rounded-t-3xl bg-card p-5 text-card-foreground lg:m-5 lg:w-[26rem] lg:flex-none lg:rounded-3xl lg:p-6 landscape:max-lg:w-[23rem] landscape:max-lg:flex-none landscape:max-lg:rounded-none landscape:max-lg:p-4"], content: RenderCase);
        RenderAbout(page);
    });

    private void RenderAbout(IView view) =>
        view.Dialog(contentStyle: ["default", "max-w-lg rounded-3xl"], title: "About", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(["block"], text: $"{Support.Name} is an AI. What you write and say goes to the services that answer you: Anthropic's language models, Microsoft's speech recognition and Google's voice. None of them trains its models on it.");
                view.Text(["block"], text: $"The app saves no sound and no conversation. When a case is closed, it keeps a short note of what was wrong and what helped, so that {Support.Name} knows it the next time. A note is deleted after {Limits.DaysKept} days, and so is everything else about you when you have not come for {Limits.DaysKept} days.");
                view.Text(["block"], text: $"Each person can call for {Limits.CallMinutesPerDay} minutes and get {Limits.AnswersPerDay} written answers a day.");
                view.OnlyHumansCan(what: "delete data", content: view =>
                    view.Button([Button.OutlineErrorSm, "h-11 self-start rounded-full px-5"], text: "Delete my data", key: "forget", onClick: DeleteMineAsync));
                view.Text(["block text-muted-foreground"], text: "This deletes the notes and the conversation on this page. The count of your call minutes and answers stays until tomorrow.");
            }));

    private void RenderMachine(IView view)
    {
        view.CoffeeMachine(_machine.Value, _happening.Value, _hand.Value, _ask.Value == Ask.Ring, onPress: async part => PressByPerson(part), style: ["absolute inset-0"]);

        view.Row(["pointer-events-none relative items-center justify-between gap-3 p-4 lg:p-8"], content: top =>
        {
            top.Heading(["min-w-0 text-xl font-semibold tracking-tight lg:text-3xl"], text: "Morello One", level: 1);

            top.Row(["pointer-events-auto shrink-0 items-center gap-1"], content: buttons =>
            {
                if (_lines.Value.Count > 0)
                {
                    buttons.Button([Button.GhostSm, Round], text: "Start over", onClick: async () => Begin(Trouble.Stone));
                }

                buttons.Button([Button.GhostSm, Round, "size-9 p-0"], icon: "info", ariaLabel: "About", key: "about", onClick: async () => _isAbout.Value = true);
            });
        });

        // The machine is a drawing, so a keyboard, a screen reader and an agent get its parts as buttons
        view.Column(["sr-only focus-within:not-sr-only focus-within:absolute focus-within:left-4 focus-within:top-20 focus-within:z-10 focus-within:rounded-2xl focus-within:bg-card focus-within:p-2"], content: list =>
        {
            foreach (var part in Enum.GetValues<Part>().Where(p => p != Part.Stone || _machine.Value is { HasStone: true, IsLidOpen: true }))
            {
                list.Button([Button.GhostSm, "justify-start"], key: part.ToString(), text: $"Machine: {Machine.NameOf(part)}", onClick: async () => PressByPerson(part));
            }
        });
    }

    private void RenderCase(IView view)
    {
        if (_sharing.Value != Sharing.Nothing)
        {
            view.Row(["shrink-0 items-center justify-between gap-3"], key: "sharing", content: row =>
            {
                row.Row(["min-w-0 items-center gap-2"], content: left =>
                {
                    left.Icon(["size-4 shrink-0 text-brand-secondary"], name: "eye");
                    left.Text(["text-sm"], text: _sharing.Value == Sharing.Press ? $"{Support.Name} sees the machine and can press its buttons" : $"{Support.Name} sees the machine");
                });
                row.Button([Button.GhostSm, Round, "shrink-0"], text: "Stop", onClick: async () => StopSharing());
            });
        }

        view.ScrollArea(["min-h-0 flex-1"], autoScroll: true, content: scroll => scroll.Column(["min-h-full justify-end gap-3 pr-2"], content: RenderLines));

        if (_ask.Value == Ask.Look)
        {
            RenderAsk(view, "look", $"Let {Support.Name} see the machine?", card =>
            {
                card.Button([Button.PrimaryMd, Round], text: "Look and press", onClick: async () => Share(Sharing.Press));
                card.Button([Button.SecondaryMd, Round, "bg-card text-foreground hover:bg-border"], text: "Only look", onClick: async () => Share(Sharing.Look));
                card.Button([Button.GhostMd, Round], text: "No", onClick: async () => Refuse());
            });
        }

        if (_ask.Value == Ask.Pump)
        {
            RenderAsk(view, "pump", "Send a new pump, for free?", card =>
            {
                card.Button([Button.PrimaryMd, Round], text: "Send the pump", onClick: async () => SendPump());
                card.Button([Button.GhostMd, Round], text: "Not now", onClick: async () => Refuse());
            });
        }

        if (_problem.Value is { } problem)
        {
            view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
        }

        RenderCallBar(view);

        // A call that has begun is paid for by its minutes, so the person can go on typing in it
        if (_caller.Value == null && _used.Value.On(Today).WhyNotAnswer is { } enough)
        {
            view.Text(["block shrink-0 rounded-2xl bg-muted px-4 py-3 text-base text-muted-foreground"], key: "enough", text: enough);
            return;
        }

        view.Composer(
            ["default"],
            key: "write",
            placeholder: $"Write to {Support.Name}",
            ariaLabel: $"Write to {Support.Name}",
            maxRows: 4,
            onSubmit: async text =>
            {
                Say(text);
            });
    }

    private static void RenderAsk(IView view, string key, string question, Action<UIView> buttons) =>
        view.Column(["shrink-0 gap-3 rounded-2xl bg-muted p-5 motion-[0:opacity-0_translate-y-[12px],100:opacity-100_translate-y-0] motion-duration-300ms"], key: key, content: card =>
        {
            card.Text(["block text-lg font-semibold leading-snug"], text: question);
            card.Row(["flex-wrap gap-2"], content: buttons);
        });

    private void RenderLines(IView view)
    {
        var lines = _lines.Value;

        if (lines.Count == 0 && _caller.Value == null)
        {
            view.Text(["block text-2xl lg:text-3xl font-semibold leading-tight tracking-tight"], text: "Your coffee machine is broken.");
            view.Text(["block text-base lg:text-lg leading-snug text-muted-foreground"], text: $"Tell {Support.Name}, an AI, what is wrong. She writes, rings you, and comes to look at the machine with you.");

            // Each of these is a message to the agent, and there is nobody to read one when the day is used up
            if (_used.Value.On(Today).WhyNotAnswer != null)
            {
                return;
            }

            view.Row(["flex-wrap gap-2 pt-1"], content: row =>
            {
                foreach (var (trouble, says) in Troubles)
                {
                    row.Button([Button.SecondaryMd, Quiet], key: says, text: says, onClick: async () =>
                    {
                        Begin(trouble);
                        Say(says);
                    });
                }
            });
            return;
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var (kind, text) = lines[i];

            switch (kind)
            {
                case LineKind.Done:
                    view.Text(["block text-sm text-muted-foreground"], key: $"line-{i}", text: text);
                    break;
                case LineKind.Person:
                    view.Text(["block max-w-[85%] self-end whitespace-pre-wrap rounded-2xl rounded-br-md bg-muted px-4 py-2 text-base leading-snug"], key: $"line-{i}", text: text);
                    break;
                default:
                    view.Text(["block whitespace-pre-wrap text-lg font-medium leading-snug"], key: $"line-{i}", text: text);
                    break;
            }
        }

        if (_isWriting.Value)
        {
            view.Row(["h-6 items-center gap-1.5"], key: "writing", props: new Dictionary<string, object> { ["aria-label"] = $"{Support.Name} is writing" }, content: dots =>
            {
                for (var i = 0; i < 3; i++)
                {
                    dots.Box([$"size-2 animate-pulse {Round} bg-muted-foreground"], key: $"dot-{i}");
                }
            });
        }
    }

    // One button for the whole call, because the microphone closes when its button leaves the page
    private void RenderCallBar(IView view) => view.Row(["shrink-0 gap-2"], key: "call-bar", content: row =>
    {
        var onCall = _caller.Value != null;
        var mine = _caller.Value == ReactiveScope.ClientId;
        var isRinging = !onCall && _ask.Value == Ask.Ring;
        var noCalls = !onCall && _used.Value.On(Today).WhyNotCall != null;
        var label = onCall ? "Hang up" : noCalls ? "No more calls today" : isRinging ? $"Answer {Support.Name}" : $"Call {Support.Name}";

        row.MicToggleButton(
            [
                $"flex h-11 lg:h-13 min-w-0 flex-1 cursor-pointer items-center justify-center gap-2 {Round} px-5 text-lg font-semibold transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-foreground disabled:cursor-default disabled:opacity-50",
                onCall ? "bg-foreground text-card hover:bg-foreground/90" : isRinging ? "bg-brand-solid text-card hover:bg-brand-solid/90" : "bg-muted text-foreground hover:bg-border",
            ],
            key: $"call-{_callNumber.Value}",
            text: label,
            permissionText: isRinging ? $"Answer {Support.Name}" : $"Call {Support.Name}",
            permissionDeniedText: "The microphone is blocked",
            disabled: noCalls || (onCall && !mine),
            onCaptureStart: capture => CallAsync(capture.ClientSessionId!.Value),
            onCaptureStop: async capture => HangUp(capture.ClientSessionId!.Value),
            content: button =>
            {
                button.Icon(["size-5"], name: onCall ? "phone-off" : isRinging ? "phone-incoming" : "phone");
                button.Text(text: label);
            });

        if (isRinging)
        {
            row.Button([Button.GhostMd, Round, "h-11 lg:h-13 shrink-0"], text: "Write instead", onClick: async () => Refuse());
        }
    });
}
