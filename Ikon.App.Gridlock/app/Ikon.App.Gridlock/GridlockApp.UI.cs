public partial class GridlockApp
{
    private const string TimerMode = "timers";
    private const string AiMode = "ai";

    private void RenderRoot(UIView view)
    {
        view.Box(["h-screen w-full overflow-hidden bg-background text-foreground flex flex-col landscape:flex-row"], content: view =>
        {
            view.Box(["flex-1 min-h-0 min-w-0 p-3 lg:p-6"], content: view =>
            {
                view.GridlockCity(interactive: !_aiOn.Value && !_paused.Value, style: ["w-full h-full"]);
            });

            view.Column(["shrink-0 w-full landscape:w-80 lg:landscape:w-88 landscape:h-full landscape:overflow-y-auto lg:justify-center gap-5 lg:gap-8 px-5 pb-6 pt-2 landscape:pt-4 lg:py-8 lg:pr-10 lg:pl-4"], content: view =>
            {
                RenderTitle(view);
                RenderMode(view);
                RenderComparison(view);
                RenderSliders(view);
            });
        });
    }

    private void RenderTitle(UIView view)
    {
        view.Row(["items-center justify-between gap-4"], content: view =>
        {
            view.Column(["gap-1"], content: view =>
            {
                view.Heading(["text-2xl lg:text-3xl font-semibold tracking-tight"], text: "Gridlock", level: 1);
                view.Text(["text-sm text-muted-foreground"], text: "Can AI beat the traffic lights?");
            });

            bool paused = _paused.Value;

            view.Row(["items-center gap-1"], content: view =>
            {
                view.Button([Button.GhostMd], ariaLabel: "About Gridlock", onClick: async () => _isAbout.Value = true,
                    content: view => view.Icon([Icon.Default], name: "info"));

                view.Button([Button.GhostMd], ariaLabel: paused ? "Play" : "Pause", onClick: () => SetPaused(!paused),
                    content: view => view.Icon([Icon.Default], name: paused ? "play" : "pause"));
            });
        });

        view.Dialog(contentStyle: ["default", "max-w-md"], title: "About Gridlock", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(["block"], "Everybody who opens Gridlock shares one city and its controls.");
                view.Text(["block"], "The AI is a decision model, Jev, reached through OpenRouter. It gets the state of the city: which lights are green and how many cars wait. Nothing about you goes to it.");
                view.Text(["block"], $"The AI runs for up to {AiAllowance.RunSeconds / 60} minutes each time somebody switches it on, up to {AiAllowance.PersonSecondsADay / 60} minutes a day for each person and up to {AiAllowance.CitySecondsADay / 3600} hours a day for everybody together.");
                view.Text(["block"], "Gridlock keeps one thing about you: how many seconds of AI you switched on today. It is deleted two days later, and there is nothing else to delete.");
            }));
    }

    private void RenderMode(UIView view)
    {
        view.Column(["gap-2"], content: view =>
        {
            view.ToggleGroupSingle([ToggleGroup.Root, "w-full"],
                value: _aiOn.Value ? AiMode : TimerMode,
                ariaLabel: "Who runs the lights",
                onValueChange: async mode => SetAi(mode == AiMode),
                content: group =>
                {
                    group.ToggleGroupItem([ToggleGroup.Item, "flex-1 h-11"], value: TimerMode, content: v => v.Text(text: "Timers"));
                    group.ToggleGroupItem([ToggleGroup.Item, "flex-1 h-11"], value: AiMode, content: v => v.Text(text: "AI"));
                });

            string hint = _notice.Value.Length > 0 ? _notice.Value
                : _aiOn.Value ? "One AI call sets every light."
                : "Tap a light to change it yourself.";

            view.Text(["text-xs text-muted-foreground"], text: hint);
        });
    }

    private void RenderComparison(UIView view)
    {
        var readout = _readout.Value;

        view.Column(["gap-3"], content: view =>
        {
            view.Row(["justify-between text-sm"], content: view =>
            {
                view.Text(["font-medium"], text: "Average speed");
                view.Text(["text-muted-foreground tabular-nums"], text: $"{readout.StoppedSeconds:0.0} s stopped per trip");
            });

            RenderSpeed(view, "Timers", readout.TimerSpeed, "bg-muted-foreground");
            RenderSpeed(view, "AI", readout.AiSpeed, "bg-success-500");
        });
    }

    private static void RenderSpeed(UIView view, string label, int? percent, string color)
    {
        view.Row(["items-center gap-3 text-sm"], content: view =>
        {
            view.Text(["w-14 text-muted-foreground"], text: label);

            view.Box(["flex-1 h-3 rounded-full bg-muted overflow-hidden"], content: view =>
            {
                view.Box([$"h-full rounded-full transition-[width] duration-500 {color}", $"w-[{percent ?? 0}%]"]);
            });

            view.Text(["w-10 text-right font-medium tabular-nums"], text: percent is { } value ? $"{value}%" : "–");
        });
    }

    private void RenderSliders(UIView view)
    {
        view.Column(["gap-4"], content: view =>
        {
            RenderSlider(view, "City", _size.Value, $"{_size.Value} × {_size.Value}", MinSize, MaxSize, SetSize);
            RenderSlider(view, "Traffic", _traffic.Value, _traffic.Value.ToString(), MinTraffic, MaxTraffic, SetTraffic);
        });
    }

    private static void RenderSlider(UIView view, string label, int value, string shown, int min, int max, Action<int> set)
    {
        view.Row(["items-center gap-3 text-sm"], content: view =>
        {
            view.Text(["w-14 text-muted-foreground"], text: label);

            view.Slider(["default", "flex-1"], value: [value], min: min, max: max, step: 1, ariaLabel: label,
                onValueChange: async values => set((int)values[0]));

            view.Text(["w-10 text-right font-medium tabular-nums"], text: shown);
        });
    }
}
