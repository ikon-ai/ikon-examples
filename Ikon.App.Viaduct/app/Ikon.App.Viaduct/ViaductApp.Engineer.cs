using System.Collections.Immutable;

/// <summary>What the engineer is doing, for everyone watching.</summary>
public sealed record EngineerWork(ImmutableList<string> Notes);

public sealed record EngineerAnswer(
    [property: Description("The number of the line to build")] int Line,
    [property: Description("One or two short, plain sentences to the person: what the line does now, and what is still wrong if anything is")] string Summary);

/// <summary>The engineer: a language model that chooses where the line goes, while code works out and checks everything else.</summary>
public partial class ViaductApp
{
    private static readonly LLMModel Engineer = LLMModel.Gpt63Astra;

    private const int MostTries = 10;
    private const double SettleReach = 90;
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan LastSettleTime = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan BetweenPictures = TimeSpan.FromMilliseconds(350);

    private readonly Reactive<EngineerWork?> _work = new(null);
    private readonly Reactive<string?> _said = new(null);
    private CancellationTokenSource? _working;

    // The UTC day on which the person asked the engineer as much as one day allows
    private readonly Reactive<DateOnly?> _enoughOn = new(null);

    // 1 from the press that asks until the engineer is done, so that two quick presses start one engineer and count once
    private int _asking;

    private bool IsEnough => _enoughOn.Value == _keeper.Today;

    private async Task AskEngineerAsync(string words)
    {
        words = Allowance.Cut(words);

        if (words.Length == 0 || _shown.Value == null || Interlocked.CompareExchange(ref _asking, 1, 0) != 0)
        {
            return;
        }

        var isWorking = false;

        try
        {
            var begun = _keeper.Now;

            if (await _keeper.AskAsync(UserId) is not { } left)
            {
                _enoughOn.Value = _keeper.Today;
                return;
            }

            _problem.Value = null;
            _said.Value = null;
            _chosen.Value = null;
            _work.Value = new EngineerWork([]);
            _working = new CancellationTokenSource();
            isWorking = true;
            var stop = _working.Token;
            var client = ReactiveScope.ClientId;
            _ = Task.Run(() => WorkAsync(words, begun, isLast: left == 0, client, stop));
        }
        finally
        {
            if (!isWorking)
            {
                Volatile.Write(ref _asking, 0);
            }
        }
    }

    private async Task WorkAsync(string words, DateTimeOffset begun, bool isLast, int client, CancellationToken stop)
    {
        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(10), "engineer");
            var (line, summary) = await PlanAsync(words, stop);

            // False when the person deleted their data meanwhile. ForgetMeAsync has already told them
            if (await KeepAsync(_ => line.Plan, begun))
            {
                _said.Value = summary;
            }
        }
        catch (Exception e)
        {
            if (!stop.IsCancellationRequested)
            {
                // Only the kind of failure: its text could hold what the person typed
                Log.Instance.Error($"The engineer failed for user {UserId}: {e.GetType().Name}");
                _problem.SetFor(client, "The engineer couldn't finish. Try again.");
            }

            // Stopped or failed, the line goes back to the one that is saved
            Show(new Viaduct(_site, Saved));
        }
        finally
        {
            if (isLast)
            {
                _enoughOn.Value = _keeper.Today;
            }

            _work.Value = null;
            Volatile.Write(ref _asking, 0);
        }
    }

    private async Task<(Viaduct Line, string Summary)> PlanAsync(string words, CancellationToken ct)
    {
        var start = new Viaduct(_site, Saved);
        var tries = new List<Viaduct> { start };

        var answer = await Emerge.Run<EngineerAnswer>(Engineer, pass =>
        {
            pass.SystemPrompt = Briefing.Task(_site);
            pass.Command = $"What the person wants: {words}\n\nThe line now, number 0:\n{Briefing.Describe(start)}";
            pass.ReasoningEffort = ReasoningEffort.Low;
            pass.MaxIterations = MostTries * 2;
            pass.MaxWallTime = TimeSpan.FromMinutes(6);
            pass.AddTool(Tool.Of("try_line", "Builds a line with these bends, slips it between buildings, and says what is wrong with it",
                ([Description("The bends in order from Kalasatama, as \"x,y x,y\"")] string bends, [Description("What you are trying, in up to eight plain words")] string note) => TryLine(bends, note, tries, ct)));
            pass.AddTool(Tool.Of("look", "Shows what stands within 200 m of a point, in detail", (double x, double y) => Briefing.Look(_site, x, y)));
        }, ct).AsTask();

        ct.ThrowIfCancellationRequested();
        var line = answer.Line >= 0 && answer.Line < tries.Count ? tries[answer.Line] : tries.MinBy(t => t.Score)!;

        // The model stops when it runs out of ideas, and what is left is then often one house the line can still be moved around
        if (line.Problems.Count > 0 && Settle(line.Plan, "Moving the line around the last problems", LastSettleTime, ct) is { Problems.Count: 0 } settled)
        {
            return (settled, "Every problem is solved, and the line can be built.");
        }

        return (line, answer.Summary);
    }

    private string TryLine(string bends, string note, List<Viaduct> tries, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (tries.Count > MostTries)
        {
            return "No tries are left. Answer with the best line so far.";
        }

        var numbers = Regex.Matches(bends, @"-?\d+(\.\d+)?").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();

        if (numbers.Count % 2 != 0 || numbers.Count / 2 > Plan.MostBends)
        {
            return $"Give at most {Plan.MostBends} bends, each as x,y.";
        }

        var plan = Saved with { Bends = [.. numbers.Chunk(2).Select(b => new Spot(Math.Clamp(b[0], 0, _site.Data.Size.W), Math.Clamp(b[1], 0, _site.Data.Size.H)))] };
        var line = Settle(plan, note, SettleTime, ct);
        tries.Add(line);
        return $"Line number {tries.Count - 1}.\n{Briefing.Describe(line)}";
    }

    private Viaduct Settle(Plan plan, string note, TimeSpan time, CancellationToken ct)
    {
        _work.Value = new EngineerWork((_work.Value?.Notes ?? []).Add(note.Trim().TrimEnd('.')));
        Show(new Viaduct(_site, plan));
        var shown = Stopwatch.StartNew();
        var line = Settling.Settle(_site, plan, SettleReach, time, TimeProvider.System, better =>
        {
            if (shown.Elapsed > BetweenPictures)
            {
                shown.Restart();
                Show(better);
            }
        }, ct);
        ct.ThrowIfCancellationRequested();
        Show(line);
        return line;
    }
}
