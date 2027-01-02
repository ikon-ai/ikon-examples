/// <summary>The planner: a language model that turns what a person asks into changes to the city.</summary>
public partial class ReachApp
{
    private const int MostListed = 25;

    private readonly Reactive<bool> _planning = new(false);
    private readonly Reactive<string?> _said = new(null);

    [Description("The planner's answer")]
    public sealed class PlannerAnswer
    {
        [Description("One or two short sentences to the person, in their language: what you changed and what it does to them, with one rounded number from the tools. No line breaks")]
        public string Say { get; set; } = "";
    }

    // The UTC day on which the person asked the planner as much as one day allows
    private readonly Reactive<DateOnly?> _enoughOn = new(null);

    // 1 from the press that asks until the planner is done, so that two quick presses start one planner and count once
    private int _asking;
    private CancellationTokenSource _planner = new();

    private bool IsEnough => _enoughOn.Value == _keeper.Today;

    private async Task AskAsync(string words)
    {
        words = Allowance.Cut(words);

        if (words.Length == 0 || _answer.Value == null || Interlocked.CompareExchange(ref _asking, 1, 0) != 0)
        {
            return;
        }

        var isPlanning = false;

        try
        {
            var begun = _keeper.Now;

            if (await _keeper.AskAsync(UserId) is not { } left)
            {
                _enoughOn.Value = _keeper.Today;
                return;
            }

            _planner = new CancellationTokenSource();
            _planning.Value = true;
            _said.Value = null;
            isPlanning = true;
            var ct = _planner.Token;
            // PlanAsync catches what goes wrong itself
            _ = Task.Run(() => PlanAsync(words, begun, isLast: left == 0, ct));
        }
        finally
        {
            if (!isPlanning)
            {
                Volatile.Write(ref _asking, 0);
            }
        }
    }

    private async Task PlanAsync(string words, DateTimeOffset begun, bool isLast, CancellationToken ct)
    {
        var changes = Mine.Changes.ToList();

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(3), "planner");
            // The pass is set up again at every step, and the planner has to see the city as it was when the person asked
            var command = $"{Situation(changes)}\n\nThe person asks: {words}";

            var answer = await Emerge.Run<PlannerAnswer>(LLMModel.Gpt63Astra, pass =>
            {
                pass.SystemPrompt =
                    $"""
                    You change the public transport of the Helsinki region for a person who wants to see what happens. They look at a
                    map of how far they get in a time by public transport and on foot, on a weekday.

                    Do what they ask with the tools, then answer. Make only the changes they asked for. When they ask how far they get from a place, use start_from. When they ask for something
                    the tools can't do, make the closest change that answers their question, and say what you did.
                    A new line needs real stop names in the order it runs. Find the names first, and give it a stop about every
                    500 m for a tram or bus and every 1500 m for a metro or train.
                    To take back a change, use remove_change. To go back to the real city, use remove_change with 0.
                    Find lines and stops by their names in Finnish. Give a change's text in the person's language, in two to six words,
                    such as Metro closed, or Tram from Pasila to Otaniemi.
                    There are at most {Changes.Most} changes at a time.
                    """;
                pass.Command = command;
                pass.ReasoningEffort = ReasoningEffort.Low;
                pass.MaxIterations = 16;
                pass.MaxWallTime = TimeSpan.FromMinutes(2);
                pass.AddTool(Tool.Of("find_lines", "Lists the lines whose number, route or vehicle has this text", ([Description("Part of a line's number or route, or bus, tram, lightrail, metro, train or ferry")] string text) => FindLines(text)));
                pass.AddTool(Tool.Of("find_stops", "Lists the names of the stops with this text in them, or of the stops around such a stop", ([Description("Part of a stop's name")] string text, [Description("Also list every stop within this many metres, at most 1500. 0 for none")] int around) => FindStops(text, around)));
                pass.AddTool(Tool.Of("close_lines", "The lines stop running", ([Description("Line numbers, or a vehicle for all of its lines, such as metro")] string[] lines, string text) => Try(changes, () => Changes.Close(_city, lines, text), ct)));
                pass.AddTool(Tool.Of("close_stop", "No vehicle stops at the stops with this exact name", (string stop, string text) => Try(changes, () => Changes.Skip(_city, stop, text), ct)));
                pass.AddTool(Tool.Of("set_frequency", "The lines run every so many minutes all day", ([Description("Line numbers, or a vehicle for all of its lines")] string[] lines, int minutes, string text) => Try(changes, () => Changes.Every(_city, lines, minutes, text), ct)));
                pass.AddTool(Tool.Of("add_line", "A new line runs both ways between the stops", ([Description("A short name, such as 16")] string name, [Description("bus, tram, lightrail, metro, train or ferry")] string vehicle, [Description("Exact stop names in order")] string[] stops, int minutes, string text) => Try(changes, () => Changes.NewLine(_city, name, vehicle, stops, minutes, text), ct)));
                pass.AddTool(Tool.Of("start_from", "Moves the person's start to the stop with this exact name", (string stop) => StartFromAsync(changes, stop, begun, ct)));
                pass.AddTool(Tool.Of("remove_change", "Takes back a change by its number, or all of them with 0", (int number) => Remove(changes, number, ct)));
            }, ct).AsTask();

            ct.ThrowIfCancellationRequested();
            await KeepAsync(_ => changes, begun);
            _said.Value = answer.Say;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The person deleted their data meanwhile. ForgetMeAsync has already put the map back and told them
        }
        catch (Exception e)
        {
            // Only the kind of failure: its text could hold what the person typed
            Log.Instance.Error($"The planner failed for user {UserId}: {e.GetType().Name}");
            Run(Mine.Changes);
            Show(Mine.Trip);
            _said.Value = "The planner didn't answer. Try again.";
        }
        finally
        {
            if (isLast)
            {
                _enoughOn.Value = _keeper.Today;
            }

            _planning.Value = false;
            Volatile.Write(ref _asking, 0);
        }
    }

    private string Try(List<Change> changes, Func<Change> make, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (changes.Count >= Changes.Most)
        {
            return $"There are already {Changes.Most} changes. Take one back first.";
        }

        try
        {
            changes.Add(make());
        }
        catch (CityException refused)
        {
            return $"Refused: {refused.Message}";
        }

        return ShowTried(changes);
    }

    private async Task<string> StartFromAsync(List<Change> changes, string stop, DateTimeOffset begun, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            var to = _city.Stops[Changes.StopsNamed(_city, stop)[0]];

            if (!await StartAsync(trip => trip with { Lat = to.Lat, Lon = to.Lon }, begun))
            {
                return "Refused: the person deleted their data meanwhile.";
            }

            return $"Done just now. {Situation(changes)}";
        }
        catch (CityException refused)
        {
            return $"Refused: {refused.Message}";
        }
    }

    private string Remove(List<Change> changes, int number, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (number < 0 || number > changes.Count)
        {
            return $"Refused: there is no change {number}.";
        }

        if (number == 0)
        {
            changes.Clear();
        }
        else
        {
            changes.RemoveAt(number - 1);
        }

        return ShowTried(changes);
    }

    private string ShowTried(List<Change> changes)
    {
        Run(changes);
        Show(Mine.Trip);
        return $"Done just now. {Situation(changes)}";
    }

    private string Situation(List<Change> changes)
    {
        var answer = _answer.Value!;
        var trip = answer.Trip;
        var list = changes.Count == 0 ? "The city is as it really is." : "Changes now:\n" + string.Join("\n", changes.Select((c, i) => $"{i + 1}. {c.Text}"));
        var now = answer.Now is { } people ? $" With the changes: {people}." : "";
        return $"The person starts near {answer.Near} at {Clock(trip.Start)} and travels at most {trip.Minutes} minutes. People living within reach in the real city: {answer.Today}.{now}\n{list}";
    }

    private string FindLines(string text)
    {
        var found = _city.Lines.Where(l => l.Mode.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase) || l.Short.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase) || l.Long.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return found.Count == 0 ? "No line has that." : List(found.Select(l => $"{l.Short} {l.Mode}: {l.Long}"), found.Count);
    }

    private string FindStops(string text, int around)
    {
        var found = Enumerable.Range(0, _city.Stops.Count).Where(i => _city.Stops[i].Name.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

        if (found.Count == 0)
        {
            return "No stop has that in its name.";
        }

        if (around > 0)
        {
            var at = _city.Stops[found[0]];
            found = [.. _city.StopsWithin(at.X, at.Y, Math.Min(around, 1500)).OrderBy(s => s.Metres).Select(s => s.Stop)];
        }

        var names = found.GroupBy(i => _city.Stops[i].Name).Select(g => $"{g.Key} ({string.Join(", ", g.SelectMany(i => _city.ModesAt[i]).Distinct())}) {_city.Stops[g.First()].Lat:0.000},{_city.Stops[g.First()].Lon:0.000}").ToList();
        return List(names, names.Count);
    }

    private static string List(IEnumerable<string> lines, int count) => string.Join("\n", lines.Take(MostListed)) + (count > MostListed ? $"\nAnd {count - MostListed} more. Search for something narrower." : "");
}
