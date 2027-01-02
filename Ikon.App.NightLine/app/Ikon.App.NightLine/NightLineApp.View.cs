public partial class NightLineApp
{
    private const string Pill = "h-14 rounded-full px-6 text-lg font-heading tracking-wide";
    private const string RoundButton = "size-11 rounded-full p-0 shadow-md";

    private static readonly ClientAudioCaptureOptions Microphone = new() { AutoGainControl = true, EchoCancellation = true, NoiseSuppression = true };

    private readonly ClientReactive<bool> _isSettings = new(false);

    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground select-none"], content: view =>
        {
            if (_air.Value is not { } air)
            {
                return;
            }

            var mine = _mine.Value;
            view.Set(air.Phase, air.IsSpeaking, air.Track, air.Seed, air.Bpm, air.Key, air.Mood, air.TrackBegan, air.Lamps, air.CallStep, air.IsHeld, air.Listeners, JsonSerializer.Serialize(air.Paper, JsonSerializerOptions.Web), air.Minute, mine.Line,
                _isTuned.Value, mine.IsOnAir && _isTyping.Value, Math.Max(_clock.Value, air.Sent), Summary(air, mine), PageOpenAsync, TuneAsync, CallInAsync);
            view.Box(["absolute right-3 top-3 z-10"], key: "menu", content: view =>
                view.Button([Button.SecondaryMd, RoundButton], key: "settings", icon: "settings", ariaLabel: "Settings", tooltip: "Settings", onClick: async () => _isSettings.Value = true));
            Desk(view, air, mine);

            if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-16 z-20 mx-auto max-w-md"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            SettingsDialog(view);
        });
    }

    /// <summary>The set in words: what a screen reader or an agent gets in place of the picture. Every word of the paper in it has been checked.</summary>
    private static string Summary(Air air, Mine mine)
    {
        var lamps = air.Lamps.Split(' ');
        var lines = string.Join(", ", lamps.Select((lamp, i) => $"line {i + 1} {(lamp == "2" ? "on the air" : lamp == "1" ? "waiting" : "free")}{(mine.Line == i + 1 ? " (yours)" : "")}"));
        var now = air.Phase == 0 ? $"Music: {air.Track}" : air.Phase == 1 ? "Mara is talking" : "A call is on the air";
        var paper = string.Join(" ", air.Paper.TakeLast(3).Select(t => $"{(t.Line > 0 ? $"Line {t.Line}" : "Mara")}: {t.Words}"));
        return string.Create(CultureInfo.InvariantCulture, $"Night Line radio. {now}. {air.Listeners} listening. Phone lines: {lines}. {paper}");
    }

    /// <summary>The strip under the set: the one thing this person can do now.</summary>
    private void Desk(UIView view, Air air, Mine mine)
    {
        view.Column(["absolute inset-x-0 bottom-0 z-10 items-center gap-2 px-3 pb-3 lg:pb-5"], key: "desk", content: view =>
        {
            if (mine.IsOnAir && _isTyping.Value)
            {
                view.Box(["w-full max-w-md"], key: "typing", content: view =>
                    view.TextField(["default", "h-12 rounded-full bg-card text-base shadow-lg"], key: "words", placeholder: "Say it to the host", ariaLabel: "What you say on the air", maxLength: Paper.Longest, clearOnSubmit: true, autoFocus: true,
                        onSubmit: TypeAsync));
            }

            view.Row(["w-full max-w-md items-center justify-center gap-2"], key: "row", content: view =>
            {
                if (mine.IsOnAir)
                {
                    var mayHold = (mine.MayTalk || air.IsHeld) && !mine.IsWrittenDown;

                    // The button stays where it is for the whole call, because a capture lasts as long as its button. Sound from outside the caller's turn is thrown away by the server
                    view.PushToTalkButton(["default", MicButton.States, $"{Pill} min-w-0 flex-1 bg-[#E5372B] text-white shadow-[0_5px_0_#8E1D15] hover:bg-[#E5372B] active:translate-y-1", mayHold ? "" : "opacity-60"],
                        key: "talk", text: mayHold ? "Hold to talk" : mine.IsWrittenDown ? "Mara is listening" : air.CallStep == (int)CallStep.Hearing ? "Mara is thinking" : "Mara is talking", permissionText: "Turn on the mic", permissionDeniedText: "Mic is blocked",
                        holdReleaseDelayMs: 300, audioOptions: Microphone);
                    view.Button([Button.SecondaryMd, "size-12 shrink-0 rounded-full p-0 shadow-md"], key: "type", icon: _isTyping.Value ? "x" : "keyboard", ariaLabel: _isTyping.Value ? "Close the keyboard" : "Type to the host",
                        onClick: async () => _isTyping.Value = !_isTyping.Value);
                    view.Button([Button.SecondaryMd, "size-12 shrink-0 rounded-full p-0 shadow-md"], key: "hangup", icon: "phone-off", ariaLabel: "Hang up", tooltip: "Hang up", onClick: HangUpAsync);
                }
                else if (mine.Line > 0)
                {
                    view.Column(["min-w-0 flex-1 rounded-full bg-card px-6 py-2 shadow-lg"], key: "waiting", content: view =>
                    {
                        view.Text(["font-heading text-lg leading-tight"], $"You are on line {mine.Line}");
                        view.Text(["text-sm leading-tight text-muted-foreground"], mine.Ahead == 0 ? "You are next" : mine.Ahead == 1 ? "1 caller before you" : $"{mine.Ahead} callers before you");
                    });
                    view.Button([Button.SecondaryMd, "size-12 shrink-0 rounded-full p-0 shadow-md"], key: "hangup", icon: "phone-off", ariaLabel: "Hang up", tooltip: "Hang up", onClick: HangUpAsync);
                }
                else if (!_isTuned.Value)
                {
                    view.Button([Button.PrimaryLg, $"{Pill} shadow-[0_5px_0_#9A5B10] active:translate-y-1"], "Tune in", key: "tune", icon: "radio", onClick: () => TuneAsync(true));
                }
                else
                {
                    view.Button([Button.PrimaryLg, $"{Pill} shadow-[0_5px_0_#9A5B10] active:translate-y-1"], "Call in", key: "call", icon: "phone", onClick: CallInAsync);
                }
            });
        });
    }

    private async Task PageOpenAsync()
    {
        _pages[ReactiveScope.ClientId] = true;
        _clock.Value = NowMs;
    }

    private async Task TuneAsync(bool isOn)
    {
        var isFirst = isOn && Ears().Length == 0;
        _isTuned.Value = isOn;

        if (isFirst)
        {
            lock (_gate)
            {
                _station.Hurry();
            }
        }

        _clock.Value = NowMs;

        if (!isOn)
        {
            Audio.Stop(MediaTargets.To(ReactiveScope.ClientId));
        }

        Show();
    }

    private void SettingsDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "rounded-3xl max-w-md max-h-[88dvh] overflow-y-auto"], title: "Night Line", description: "", open: _isSettings.Value, onOpenChange: async open => _isSettings.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.CopyField(app.JoinUrl(new { }), label: "Link to Night Line", style: ["default", "w-full"], key: "link");
                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "Mara, the host, is an AI, and everything she reports is made up. The music is made in your browser from numbers. No recording is played.");
                    view.Text(["block"], "On the air, when you hold the button, Deepgram turns your voice into words. It keeps neither the sound nor the words, and trains no AI on them. Nobody else ever hears your voice.");
                    view.Text(["block"], "OpenAI checks your words before anybody reads them, and keeps nothing. Words that pass go as text to an AI from Anthropic, which first reads them for contact details, links and names of private people, and then answers as the host. Words that pass both checks are shown to everybody who has Night Line open, for ten minutes at most. Anthropic may keep the text for 30 days, or for two years if it looks like abuse, and trains no AI on it.");
                    view.Text(["block"], "The host speaks with an AI voice from Microsoft, which keeps none of her lines.");
                    view.Text(["block"], "Kept for you: only how much you used today. It stays when you delete your data, and is deleted two days later.");
                    view.Text(["block"], "Fonts: Righteous by Astigmatic, Josefin Sans by Santiago Orozco, Special Elite by Astigmatic. SIL Open Font License and Apache License 2.0.");
                });
                view.AlertDialog(title: "Delete your data?", description: "You leave the phone lines, and what you said goes off the paper for everybody.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
