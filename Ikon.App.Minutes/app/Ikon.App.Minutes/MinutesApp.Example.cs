/// <summary>Plays the example call, for each visitor on their own.</summary>
public partial class MinutesApp
{
    private static readonly TimeSpan BeforeExample = TimeSpan.FromSeconds(0.6);
    private static readonly TimeSpan BetweenLines = TimeSpan.FromSeconds(0.45);

    // About what a real call takes from the end of a sentence to its piece
    private static readonly TimeSpan BeforeWork = TimeSpan.FromSeconds(0.7);
    private const int GrowthSteps = 9;
    private static readonly TimeSpan GrowthStep = TimeSpan.FromMilliseconds(150);

    private readonly ConcurrentDictionary<int, CancellationTokenSource> _players = new();
    private readonly ClientReactive<Show?> _show = new(null);
    private Example? _example;

    /// <summary>What a visitor sees of the example now.</summary>
    /// <param name="Talking">Who is talking.</param>
    /// <param name="Words">What they are saying.</param>
    /// <param name="Answer">What the AI said aloud last.</param>
    public sealed record Show(Call Call, bool HasSound)
    {
        public string Talking { get; init; } = "";
        public string Words { get; init; } = "";
        public string? Answer { get; init; }
        public ImmutableDictionary<string, Growth> Growing { get; init; } = ImmutableDictionary<string, Growth>.Empty;
        public bool IsOver { get; init; }
    }

    private void PlayExample(int client, bool hasSound)
    {
        StopExample(client);
        var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        _players[client] = stop;
        _show.SetFor(client, new Show(_example!.Start(), hasSound));
        PlayExampleAsync(client, _example, hasSound, stop.Token).ObserveInBackground();
    }

    private void StopExample(int client)
    {
        if (_players.TryRemove(client, out var player))
        {
            player.Cancel();
            Audio.Stop(MediaTargets.To([client]), "example");
            _show.SetFor(client, null);
        }
    }

    private async Task PlayExampleAsync(int client, Example example, bool hasSound, CancellationToken stop)
    {
        var gate = new Lock();
        var clock = Stopwatch.StartNew();
        var names = new Dictionary<string, string>();
        var work = Task.CompletedTask;

        try
        {
            await Task.Delay(BeforeExample, stop);

            for (var i = 0; i < example.Steps.Count; i++)
            {
                var step = example.Steps[i];
                var from = clock.Elapsed.TotalSeconds;
                var isAnswer = step.Who.Length == 0;
                var person = isAnswer ? "" : example.PersonId(step.Who);
                Update(s => s with { Talking = person, Words = isAnswer ? "" : step.Say, Answer = isAnswer ? step.Say : s.Answer });

                if (hasSound)
                {
                    await PlayLineAsync(client, i);
                }

                foreach (var name in step.Agree ?? [])
                {
                    Update(s => s with { Call = Rules.Agree(s.Call, names[name], person) });
                }

                await Task.Delay(TimeSpan.FromSeconds(step.Seconds), stop);
                Line? line = null;
                Update(s =>
                {
                    var call = isAnswer ? Rules.SayAloud(s.Call, step.Say, from) : s.Call;

                    if (!isAnswer)
                    {
                        (call, line) = Rules.Say(call, person, step.Say, from, clock.Elapsed.TotalSeconds);
                    }

                    return s with { Call = call, Talking = "", Words = "" };
                });

                if (line != null && step.Work is { Count: > 0 } works)
                {
                    // The others go on talking meanwhile, as in a real call
                    await work;
                    work = WorkAsync(works, line);
                }

                await Task.Delay(BetweenLines, stop);
            }

            await work;
            await Task.Delay(TimeSpan.FromSeconds(1), stop);
            Update(s => s with { Answer = null, IsOver = true });
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The visitor joined a call, left or started it again
        }

        async Task WorkAsync(IReadOnlyList<Example.Work> works, Line line)
        {
            try
            {
                await Task.Delay(BeforeWork, stop);
                await Task.WhenAll(works.Select(w => MakeAsync(w, line)));
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // As above
            }
        }

        async Task MakeAsync(Example.Work one, Line line)
        {
            Moved? moved = null;
            Update(s => s with { Call = (moved = Example.Make(s.Call, one, line, names, clock.Elapsed.TotalSeconds)).Call });
            var id = moved!.PieceId;

            if (!moved.NeedsWriter)
            {
                return;
            }

            if (_show.ValueFor(client)?.Call.Find(id) is { IsEmpty: true })
            {
                for (var i = 0; i < GrowthSteps; i++)
                {
                    var rows = (one.Rows ?? []).Take(1 + ((one.Rows?.Count ?? 0) * i / GrowthSteps)).Select(r => r.ToImmutableList()).ToImmutableList();
                    var growth = new Growth(one.Body[..(one.Body.Length * i / GrowthSteps)], rows);
                    Update(s => s with { Growing = s.Growing.SetItem(id, growth) });
                    await Task.Delay(GrowthStep, stop);
                }
            }

            Update(s => s with { Call = Example.Finish(s.Call, one, line, id, clock.Elapsed.TotalSeconds), Growing = s.Growing.Remove(id) });
        }

        void Update(Func<Show, Show> change)
        {
            lock (gate)
            {
                stop.ThrowIfCancellationRequested();

                if (_show.ValueFor(client) is { } show)
                {
                    _show.SetFor(client, change(show));
                }
            }
        }
    }

    /// <param name="step">Which line of the example it is. The files are made by <c>scripts/example-voices.py</c>.</param>
    private async Task PlayLineAsync(int client, int step)
    {
        var file = new Uri(await app.Files.Public.GetAbsoluteUrlAsync($"example/{step + 1:00}.mp3"));
        Audio.Play(MediaTargets.To([client]), file, new PlayOptions { Slot = "example", Mode = AudioMixMode.Replace });
    }

    /// <summary>Plays the line that a piece of the example came from.</summary>
    private Task PlayMomentAsync(Line line)
    {
        var step = _example!.Steps.ToList().FindIndex(s => s.Say == line.Text);
        return step < 0 ? Task.CompletedTask : PlayLineAsync(ReactiveScope.ClientId, step);
    }
}
