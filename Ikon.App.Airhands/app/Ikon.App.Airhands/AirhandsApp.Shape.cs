/// <summary>The glass: what hands do to it, and telling everybody where it is.</summary>
public partial class AirhandsApp
{
    private readonly ConcurrentDictionary<Studio, int> _failedBeats = new();

    private void ShapeGlass(int client, HandsInput input)
    {
        if (_studios.TryGetValue(client, out var studio) && !studio.Shape(client, input.No, input.Tools, input.Pose, DateTimeOffset.UtcNow))
        {
            Log.Instance.Debug($"What client {client} did to the glass was refused");
        }
    }

    /// <summary>Lets all glass settle thirty times a second, tells the pages, and ends challenges whose time is up.</summary>
    private async Task BeatAsync()
    {
        using var timer = new PeriodicTimer(BeatEvery);
        var clock = Stopwatch.StartNew();
        var isBusy = false;

        while (await timer.WaitForNextTickAsync(app.StoppingToken))
        {
            clock.Restart();
            var now = DateTimeOffset.UtcNow;

            foreach (var studio in _studios.Values.Distinct().ToList())
            {
                try
                {
                    foreach (var telling in studio.Beat(now, isBusy))
                    {
                        await app.SendMessageAsync(new LumpState { Lump = telling.Lump, Tick = telling.Tick, Heard = telling.Heard, Grains = telling.Grains, Hands = telling.Hands }, telling.Client);
                    }

                    if (studio.EndShaping(now) is { } made)
                    {
                        Show(studio);
                        Task.Run(() => GuessAsync(studio, made)).ObserveInBackground();
                    }

                    _failedBeats.TryRemove(studio, out _);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // One workshop whose beat fails must not stop the others. The next beat tells its pages again, and a
                    // workshop that keeps failing is told about once, and then every half minute
                    var failed = _failedBeats.AddOrUpdate(studio, 1, (_, n) => n + 1);

                    if (failed == 3 || failed % 900 == 0)
                    {
                        Log.Instance.Warning($"The glass of a workshop in room {app.SessionIdentity.Room} has failed {failed} beats in a row: {e.Message}");
                    }
                }
            }

            // When this beat took too long, the glass settles half as fast in the next one, so that the beats aren't late
            isBusy = clock.Elapsed > BeatEvery * 0.8;
        }
    }

    private async Task StartAgainAsync()
    {
        var studio = StudioOf(ReactiveScope.ClientId);

        if (studio.Round.Stage != RoundStage.None)
        {
            throw new UserException("Wait until the challenge is over.");
        }

        studio.StartAgain();
        Show(studio);
        WickAsync(studio, Wick.One(Wick.Fresh)).ObserveInBackground();
    }
}
