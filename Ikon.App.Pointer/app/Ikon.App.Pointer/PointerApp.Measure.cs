/// <summary>Measures how often the pointer hits, on made-up screens where the right place is known. How to run it is in pointer-spec.md.</summary>
public partial class PointerApp
{
    /// <param name="Right">The places that are right. None when nothing on the screen leads there.</param>
    public sealed record Trial(string Screen, string Question, double[][] Right);

    public sealed record Shot(string Screen, string Question, string Result, bool FirstHit, double FirstSeconds, double Seconds, string Said, string Control);

    /// <param name="first">The model of the first look. Empty for the one in the app.</param>
    /// <param name="second">The model of the second look. Empty for the one in the app.</param>
    [RequireRole("admin")]
    [Function(Name = "measure", Description = "Measures the aim on made-up screens", Visibility = FunctionVisibility.External)]
    public async Task<string> MeasureAsync(string first = "", string second = "", int most = 100)
    {
        var (eye, glass) = (first.Length == 0 ? Looker.First : Enum.Parse<LLMModel>(first), second.Length == 0 ? Looker.Second : Enum.Parse<LLMModel>(second));
        var trials = JsonSerializer.Deserialize<Trial[]>(await app.Files.Private.ReadTextAsync("measure/questions.json"))!.Take(most).ToArray();
        var pictures = new Dictionary<string, Picture>();

        foreach (var screen in trials.Select(t => t.Screen).Distinct())
        {
            pictures[screen] = new Picture(await app.Files.Private.ReadBytesAsync($"measure/{screen}.jpg"));
        }

        using var budget = app.Costs.Budget("measure", maxCredits: 500);
        using var desks = new SemaphoreSlim(4);
        var shots = await Task.WhenAll(trials.Select(async trial =>
        {
            await desks.WaitAsync();

            try
            {
                return Judge(trial, await Looker.LookAsync(pictures[trial.Screen], new Help(trial.Question).Situation(Why.Ask), CancellationToken.None, eye, glass));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"The question «{trial.Question}» about {trial.Screen} failed with {eye}: {e.Message}");
                return new Shot(trial.Screen, trial.Question, "failed", false, 0, 0, e.Message, "");
            }
            finally
            {
                desks.Release();
            }
        }));

        var times = shots.Where(s => s.Seconds > 0).Select(s => s.Seconds).Order().ToArray();
        var report = new
        {
            First = $"{eye}",
            Second = $"{glass}",
            Asked = shots.Length,
            Hit = shots.Count(s => s.Result == "hit"),
            RightlyUnsure = shots.Count(s => s.Result == "rightly unsure"),
            Unsure = shots.Count(s => s.Result == "unsure"),
            Miss = shots.Count(s => s.Result == "miss"),
            Failed = shots.Count(s => s.Result == "failed"),
            FirstLookAloneHits = shots.Count(s => s.FirstHit),
            MedianSeconds = times.Length == 0 ? 0 : Math.Round(times[times.Length / 2], 1),
            SlowestSeconds = times.Length == 0 ? 0 : Math.Round(times[^1], 1),
            Credits = Math.Round(await budget.SettledCreditsAsync(), 2),
        };
        Log.Instance.Info($"Measured the aim: {JsonSerializer.Serialize(report)}\n{string.Join('\n', shots.Where(s => s.Result is not ("hit" or "rightly unsure") || !s.FirstHit).Select(s => JsonSerializer.Serialize(s)))}");
        return JsonSerializer.Serialize(report);
    }

    private static Shot Judge(Trial trial, Sight sight)
    {
        var right = trial.Right.Select(r => new Box(r[0], r[1], r[2], r[3])).ToArray();
        var isFirstHit = sight.First.What == "point" ? right.Any(r => r.Has(sight.Guess.Middle)) : right.Length == 0;
        var result = (sight.Place, right.Length) switch
        {
            (null, 0) => "rightly unsure",
            (null, _) => "unsure",
            ({ } place, _) => right.Any(r => r.Has(place.Middle)) ? "hit" : "miss",
        };
        return new Shot(trial.Screen, trial.Question, result, isFirstHit, Math.Round(sight.FirstSeconds, 1), Math.Round(sight.Seconds, 1), $"{sight.First.What} {sight.First.Sure}: {sight.First.Say}", sight.First.Control);
    }
}
