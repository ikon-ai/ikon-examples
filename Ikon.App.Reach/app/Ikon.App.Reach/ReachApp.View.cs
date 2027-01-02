public partial class ReachApp
{
    private const int Earliest = 5 * 3600;
    private const int Latest = 24 * 3600;
    private static readonly int[] Limits = [15, 30, 45, 60];
    private static readonly string[] Examples = ["What if the metro stopped?", "A tram from Pasila to Otaniemi", "Every bus runs every 5 minutes"];

    private void Render(IView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-background"], content: root =>
        {
            if (_answer.Value is not { } answer)
            {
                return;
            }

            root.ReachMap(answer.Picture, _network.Value, onPlace: PlaceAsync, style: ["absolute inset-0"]);

            root.Column(["pointer-events-none absolute inset-x-0 bottom-0 gap-2 p-3 md:right-auto md:w-[25rem] md:p-5 max-lg:landscape:w-[23rem] max-lg:landscape:p-3"], content: side =>
            {
                if (_problem.Value is { } problem)
                {
                    side.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
                }

                side.Column(["pointer-events-auto max-h-[calc(100dvh-1.5rem)] gap-4 overflow-y-auto rounded-3xl bg-card p-5 shadow-xl max-md:gap-3 max-md:p-4 max-lg:landscape:gap-2 max-lg:landscape:p-4"], content: card => RenderCard(card, answer));
            });

            RenderSources(root);
        });
    }

    private void RenderCard(IView card, Answer answer)
    {
        var trip = answer.Trip;

        card.Column(["gap-0.5"], content: top =>
        {
            top.Row(["flex-wrap items-baseline gap-x-3"], content: row =>
            {
                row.Heading(["text-4xl font-bold tracking-tight max-md:text-3xl max-lg:landscape:text-2xl"], text: People(answer.Now ?? answer.Today), level: 1);

                if (answer.Now is { } now && now != answer.Today)
                {
                    row.Text(["text-lg font-semibold", now < answer.Today ? "text-destructive" : "text-brand-secondary"], text: $"{(now < answer.Today ? "−" : "+")}{People(Math.Abs(now - answer.Today))}");
                }
            });
            top.Text(["block text-sm leading-snug text-muted-foreground"], text: $"people live within {trip.Minutes} minutes of {answer.Near}");
        });

        card.ToggleGroupSingle([ToggleGroup.Root, "w-full"], value: $"{trip.Minutes}", ariaLabel: "How long you travel",
            onValueChange: async minutes =>
            {
                if (int.TryParse(minutes, out var picked) && Limits.Contains(picked))
                {
                    await MoveAsync(trip with { Minutes = picked }, done: true);
                }
            },
            content: group =>
            {
                foreach (var limit in Limits)
                {
                    group.ToggleGroupItem([ToggleGroup.Item, "flex-1"], value: $"{limit}", key: $"{limit}", content: item => item.Text(text: $"{limit} min"));
                }
            });

        card.Row(["items-center gap-4"], content: row =>
        {
            row.Slider(trip.Start / 60, ["default", "flex-1"], min: Earliest / 60, max: Latest / 60, step: 5, ariaLabel: "When you leave",
                onValueChange: minute => MoveAsync(trip with { Start = (int)minute * 60 }, done: false),
                onValueCommit: minute => MoveAsync(trip with { Start = (int)minute * 60 }, done: true));
            row.Text(["w-12 text-right text-sm font-semibold tabular-nums"], text: Clock(trip.Start));
        });

        if (_said.Value is { } said)
        {
            card.Text(["block text-sm leading-snug"], text: said);
        }

        RenderChanges(card);

        if (IsEnough)
        {
            card.Text(["block rounded-xl bg-muted p-3 text-sm leading-snug"], text: Allowance.Enough);
            return;
        }

        card.TextField([Input.Default, "h-11 border-0 bg-muted text-base shadow-none"],
            placeholder: _planning.Value ? "Changing the city" : "Change the city",
            ariaLabel: "Change the city",
            maxLength: Allowance.LongestQuestion,
            disabled: _planning.Value,
            clearOnSubmit: true,
            onSubmit: AskAsync);
    }

    private void RenderChanges(IView card)
    {
        var changes = Mine.Changes;

        if (_planning.Value)
        {
            card.Row(["items-center gap-2 text-sm"], content: row =>
            {
                row.Spinner(size: SpinnerSize.Sm);
                row.Text(text: "Working out the timetable");
            });
            return;
        }

        if (changes.Count == 0 && IsEnough)
        {
            return;
        }

        card.Row(["gap-1.5 overflow-x-auto"], content: row =>
        {
            for (var i = 0; i < changes.Count; i++)
            {
                var change = changes[i];
                row.Button([Button.SecondarySm, "shrink-0 gap-1.5 rounded-full"], key: $"{i}-{change.Text}", ariaLabel: $"Take back: {change.Text}", onClick: async () =>
                {
                    _said.Value = null;
                    await KeepAsync(kept => [.. kept.Where(c => c != change)], _keeper.Now);
                }, content: button =>
                {
                    button.Text(text: change.Text);
                    button.Icon(["size-3.5"], name: "x");
                });
            }

            if (changes.Count == 0)
            {
                foreach (var example in Examples)
                {
                    row.Button([Button.SecondarySm, "shrink-0 rounded-full"], key: example, text: example, onClick: () => AskAsync(example));
                }
            }
        });
    }

    private void RenderSources(IView root) => root.Dialog(
        title: "Where the numbers come from",
        contentStyle: ["default", "max-w-lg"],
        trigger: trigger => trigger.Button([Button.SecondarySm, "absolute right-3 top-3 rounded-full bg-card"], icon: "info", ariaLabel: "Where the numbers come from"),
        content: content => content.Column(["gap-3 text-sm"], content: list =>
        {
            list.Text(["block leading-relaxed"], text: $"The timetable is that of {DateOnly.Parse(_city.Meta.Day, CultureInfo.InvariantCulture):d MMMM yyyy}. You walk at {Timetable.WalkSpeed * 3.6:0.0} km/h, and a new line runs at the usual speed of its kind.");

            foreach (var source in _city.Meta.Sources)
            {
                list.Column(["gap-0"], key: source.Title, content: row =>
                {
                    row.Text(["block font-medium"], text: source.Title);
                    row.Text(["block text-muted-foreground"], text: $"{source.Publisher}, {source.Licence}");
                });
            }

            list.Column(["gap-0"], content: row =>
            {
                row.Text(["block font-medium"], text: "Map");
                row.Text(["block text-muted-foreground"], text: "OpenFreeMap, OpenMapTiles, data from OpenStreetMap contributors, ODbL");
            });

            list.Column(["gap-1 border-t border-border pt-3"], content: yours =>
            {
                yours.Text(["block font-medium"], text: "Where your pin and your words go");
                yours.Text(["block leading-relaxed text-muted-foreground"], text: "What you type to the planner goes to OpenAI with the name of the stop nearest to your pin, your times and your changes. OpenAI keeps it for up to 30 days and doesn't train on it. The map is loaded from OpenFreeMap, which can see which area you look at.");
                yours.Text(["block leading-relaxed text-muted-foreground"], text: $"Your pin, your times and your changes are kept so that you find them again, and deleted when you haven't come for {Keeper.Lifetime.Days} days. The planner answers {Allowance.QuestionsPerDay} questions a day. When you delete your data, today's count of questions stays until tomorrow.");
                yours.Button([Button.OutlineErrorSm, "mt-1 self-start"], text: "Delete my data", onClick: ForgetMeAsync);
            });
        }));

    private static string Clock(int seconds) => $"{seconds / 3600 % 24}:{seconds / 60 % 60:00}";

    private static string People(int people) => (people < 1000 ? people : (int)Math.Round(people / 1000.0) * 1000).ToString("N0", CultureInfo.InvariantCulture);
}
